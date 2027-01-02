using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>One dot of ink as it sits at rest: where, which way the surface faces there, the bones that carry it (places in the
/// drawing's own list of bones) with how much each does, its colour (red in the low byte), half its width (m), how much of the
/// skin it covers, and (Soft) whether that fades to nothing at its edge.</summary>
internal readonly record struct InkPoint(Vector3 At, Vector3 Normal, int[] Bones, float[] Weights, uint Colour, float Half, float Opacity = 1f, bool Soft = false);

/// <summary>A dot, and the one a line comes to it from (null: none).</summary>
internal readonly record struct InkLine(InkPoint? From, InkPoint To);

/// <summary>What's drawn in one colour in one small cube, never changed after: more drawn there makes another. Small, so each
/// is drawn sharp, and only the one drawn in is made anew. Latest: its last dot's place in the drawing.</summary>
internal sealed record InkPatch((long Cell, uint Colour) Key, InkLine[] Lines, int Latest);

/// <summary>The drawing as it is at one moment, never changed after: the card's side reads it on another thread. The patches are
/// in the order they're drawn in, the newest ink last. Generation: another one after everything was wiped.</summary>
internal sealed record InkSheet(InkPatch[] Patches, string[] Bones, int Generation) {
    /// <summary>How many bones a drawing can have.</summary>
    internal const int BoneSlots = 256;
}

/// <summary>One drawing, stroke by stroke: what's on your own body, or what's on the things round you.</summary>
internal sealed class InkDrawing {
    private const int PointsMost = 30000;   // (a scribbled-on wall is soon thousands)
    private const float CellSize = 0.08f;   // (m: up close, about as much of the screen as the renderer draws sharp)

    // (a press of the button: where in the points it began, and the ones it rubbed out)
    private sealed record Step(int From, List<int> Rubbed);
    // (a step taken back, with what it had drawn: to be done again)
    private sealed record Undone(InkPoint[] Points, bool[] Joined, List<int> Rubbed);

    private readonly List<InkPoint> points = new();
    private readonly List<bool> joined = new();    // (a line comes from the point before)
    private readonly List<bool> gone = new();      // (rubbed out: still held, to be brought back)
    private readonly List<Step> steps = new();
    private readonly Stack<Undone> undone = new();
    private readonly List<string> bones = new();   // (only grows until all's wiped: the places in it hold for a mesh that's still shown)
    private readonly Dictionary<(long, uint), List<int>> cells = new();   // (which points are in which)
    private readonly Dictionary<(long, uint), InkPatch> patches = new();  // (those still as their cell is)
    private int generation;
    private InkSheet? sheet;

    internal bool Full => points.Count >= PointsMost;
    internal bool Empty => cells.Count == 0;

    /// <summary>A bone's place in this drawing's list, put there if it's new. -1: no room.</summary>
    internal int BoneSlot(string name) {
        var slot = bones.IndexOf(name);
        if(slot >= 0 || bones.Count >= InkSheet.BoneSlots) return slot;
        bones.Add(name);
        return bones.Count - 1;
    }

    /// <summary>The name of the bone in that place of the list.</summary>
    internal string Bone(int slot) => bones[slot];

    /// <summary>A new stroke: what's added or rubbed out from here on is taken back together.</summary>
    internal void Begin() {
        if(steps.Count == 0 || steps[^1].From != points.Count || steps[^1].Rubbed.Count > 0) steps.Add(new(points.Count, new()));
    }

    /// <summary>What was taken back is let go of: something else has been drawn.</summary>
    internal void ForgetUndone() => undone.Clear();

    internal void Add(InkPoint point, bool join) {
        if(Full) return;
        joined.Add(join && points.Count > 0);
        gone.Add(false);
        points.Add(point);
        Put(points.Count - 1);
    }

    /// <summary>Is there ink within <paramref name="radius"/> of that spot, on the side facing that way?</summary>
    internal bool Touches(Vector3 at, Vector3 normal, float radius) {
        for(var i = 0; i < points.Count; i++)
            if(Near(i, at, normal, radius)) return true;
        return false;
    }

    /// <summary>The dots there rubbed out.</summary>
    internal void Rub(Vector3 at, Vector3 normal, float radius) {
        if(steps.Count == 0) Begin();
        for(var i = 0; i < points.Count; i++) {
            if(!Near(i, at, normal, radius)) continue;
            Take(i);
            steps[^1].Rubbed.Add(i);
        }
    }

    private bool Near(int i, Vector3 at, Vector3 normal, float radius) {
        if(gone[i]) return false;
        var reach = radius + points[i].Half;
        // (the other side of a wrist is nearer than the eraser is wide)
        return Vector3.DistanceSquared(points[i].At, at) <= reach * reach && Vector3.Dot(points[i].Normal, normal) > 0;
    }

    /// <summary>The last stroke taken back.</summary>
    internal void Undo() {
        // (a press that left nothing is no stroke)
        while(steps.Count > 0 && steps[^1].From >= points.Count && steps[^1].Rubbed.Count == 0) steps.RemoveAt(steps.Count - 1);
        if(steps.Count == 0) return;
        var (from, rubbed) = steps[^1];
        steps.RemoveAt(steps.Count - 1);
        foreach(var i in rubbed) Put(i);
        var added = points.Count - from;
        undone.Push(new(points.GetRange(from, added).ToArray(), joined.GetRange(from, added).ToArray(), rubbed));
        for(var i = points.Count - 1; i >= from; i--)
            if(!gone[i]) Take(i);
        points.RemoveRange(from, added);
        joined.RemoveRange(from, added);
        gone.RemoveRange(from, added);
    }

    /// <summary>The stroke last taken back, done again.</summary>
    internal void Redo() {
        if(!undone.TryPop(out var again)) return;
        steps.Add(new(points.Count, again.Rubbed));
        for(var i = 0; i < again.Points.Length; i++) {
            joined.Add(again.Joined[i]);
            gone.Add(false);
            points.Add(again.Points[i]);
            Put(points.Count - 1);
        }
        foreach(var i in again.Rubbed)
            if(!gone[i]) Take(i);
    }

    internal void Clear() {
        undone.Clear();
        if(points.Count == 0 && bones.Count == 0) return;
        points.Clear();
        joined.Clear();
        gone.Clear();
        steps.Clear();
        bones.Clear();
        cells.Clear();
        patches.Clear();
        generation++;
        sheet = null;
    }

    /// <summary>The dots there are, in the order they were put, each with the one a line comes from.</summary>
    internal IEnumerable<InkLine> Lines() {
        for(var i = 0; i < points.Count; i++)
            if(!gone[i]) yield return LineTo(i);
    }

    /// <summary>The drawing as it is now: the same one until it changes. Null: nothing's drawn.</summary>
    internal InkSheet? Sheet() {
        if(cells.Count == 0) return null;
        if(sheet != null) return sheet;
        var all = new InkPatch[cells.Count];
        var n = 0;
        foreach(var (key, inIt) in cells) {
            if(!patches.TryGetValue(key, out var patch)) patches[key] = patch = PatchOf(key, inIt);
            all[n++] = patch;
        }
        Array.Sort(all, static (a, b) => a.Latest.CompareTo(b.Latest));
        return sheet = new(all, bones.ToArray(), generation);
    }

    private InkPatch PatchOf((long, uint) key, List<int> inIt) {
        var lines = new InkLine[inIt.Count];
        for(var i = 0; i < lines.Length; i++) lines[i] = LineTo(inIt[i]);
        return new(key, lines, inIt[^1]);
    }

    private InkLine LineTo(int i) => new(joined[i] && !gone[i - 1] ? points[i - 1] : null, points[i]);

    private void Put(int i) {
        gone[i] = false;
        var key = KeyOf(points[i]);
        if(!cells.TryGetValue(key, out var inIt)) cells[key] = inIt = new();
        // (in the order they were put: the last is the newest)
        var at = inIt.BinarySearch(i);
        if(at < 0) inIt.Insert(~at, i);
        Changed(i, key);
    }

    private void Take(int i) {
        gone[i] = true;
        var key = KeyOf(points[i]);
        var inIt = cells[key];
        var at = inIt.BinarySearch(i);
        if(at >= 0) inIt.RemoveAt(at);
        if(inIt.Count == 0) cells.Remove(key);
        Changed(i, key);
    }

    // (its own cube, and that of the dot a line goes on to from it)
    private void Changed(int i, (long, uint) key) {
        patches.Remove(key);
        if(i + 1 < points.Count && joined[i + 1]) patches.Remove(KeyOf(points[i + 1]));
        sheet = null;
    }

    private static (long, uint) KeyOf(in InkPoint point) =>
        (((long)MathF.Floor(point.At.X / CellSize) & 0xFFFFF) | (((long)MathF.Floor(point.At.Y / CellSize) & 0xFFFFF) << 20) |
         (((long)MathF.Floor(point.At.Z / CellSize) & 0xFFFFF) << 40), point.Colour);
}
