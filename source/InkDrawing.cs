using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>One dot of ink as it sits at rest: where, which way the surface faces there, the bones that carry it (places in the
/// drawing's own list of bones) with how much each does, its colour (red in the low byte) and half its width (m).</summary>
internal readonly record struct InkPoint(Vector3 At, Vector3 Normal, int[] Bones, float[] Weights, uint Colour, float Half);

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

    private readonly List<InkPoint> points = new();
    private readonly List<bool> joined = new();    // (a line comes from the point before)
    private readonly List<int> strokes = new();    // (where in the points each press of the button began)
    private readonly List<string> bones = new();   // (only grows until all's wiped: the places in it hold for a mesh that's still shown)
    private readonly Dictionary<(long, uint), List<int>> cells = new();   // (which points are in which)
    private readonly Dictionary<(long, uint), InkPatch> patches = new();  // (those still as their cell is)
    private int generation;
    private InkSheet? sheet;

    internal bool Full => points.Count >= PointsMost;
    internal bool Empty => points.Count == 0;

    /// <summary>A bone's place in this drawing's list, put there if it's new. -1: no room.</summary>
    internal int BoneSlot(string name) {
        var slot = bones.IndexOf(name);
        if(slot >= 0 || bones.Count >= InkSheet.BoneSlots) return slot;
        bones.Add(name);
        return bones.Count - 1;
    }

    /// <summary>The name of the bone in that place of the list.</summary>
    internal string Bone(int slot) => bones[slot];

    /// <summary>A new stroke: what's added from here on is taken back together.</summary>
    internal void Begin() {
        if(strokes.Count == 0 || strokes[^1] != points.Count) strokes.Add(points.Count);
    }

    internal void Add(InkPoint point, bool join) {
        if(Full) return;
        var key = KeyOf(point);
        if(!cells.TryGetValue(key, out var inIt)) cells[key] = inIt = new();
        inIt.Add(points.Count);
        joined.Add(join && points.Count > 0);
        points.Add(point);
        Changed(key);
    }

    /// <summary>The last stroke taken back.</summary>
    internal void Undo() {
        // (a press that left nothing is no stroke)
        while(strokes.Count > 0 && strokes[^1] >= points.Count) strokes.RemoveAt(strokes.Count - 1);
        if(strokes.Count == 0) return;
        var from = strokes[^1];
        strokes.RemoveAt(strokes.Count - 1);
        for(var i = points.Count - 1; i >= from; i--) {
            var key = KeyOf(points[i]);
            var inIt = cells[key];
            inIt.RemoveAt(inIt.Count - 1);
            if(inIt.Count == 0) cells.Remove(key);
            Changed(key);
        }
        points.RemoveRange(from, points.Count - from);
        joined.RemoveRange(from, joined.Count - from);
    }

    internal void Clear() {
        if(points.Count == 0 && bones.Count == 0) return;
        points.Clear();
        joined.Clear();
        strokes.Clear();
        bones.Clear();
        cells.Clear();
        patches.Clear();
        generation++;
        sheet = null;
    }

    /// <summary>The drawing as it is now: the same one until it changes. Null: nothing's drawn.</summary>
    internal InkSheet? Sheet() {
        if(points.Count == 0) return null;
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
        for(var i = 0; i < lines.Length; i++) lines[i] = new(joined[inIt[i]] ? points[inIt[i] - 1] : null, points[inIt[i]]);
        return new(key, lines, inIt[^1]);
    }

    private void Changed((long, uint) key) {
        patches.Remove(key);
        sheet = null;
    }

    private static (long, uint) KeyOf(in InkPoint point) =>
        (((long)MathF.Floor(point.At.X / CellSize) & 0xFFFFF) | (((long)MathF.Floor(point.At.Y / CellSize) & 0xFFFFF) << 20) |
         (((long)MathF.Floor(point.At.Z / CellSize) & 0xFFFFF) << 40), point.Colour);
}
