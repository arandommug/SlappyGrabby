using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>One dot of ink as it sits on the body at rest: where, which way the skin faces there, and the bones that carry it
/// (places in the drawing's own list of bones), with how much each does.</summary>
internal readonly record struct InkPoint(Vector3 At, Vector3 Normal, int[] Bones, float[] Weights);

/// <summary>A dot, and the one a line comes to it from (null: none).</summary>
internal readonly record struct InkLine(InkPoint? From, InkPoint To);

/// <summary>What's drawn in one small cube of the body at rest, never changed after: more drawn there makes another. Small, so
/// each is drawn sharp, and only the one drawn in is made anew.</summary>
internal sealed record InkPatch(long Cell, InkLine[] Lines);

/// <summary>The drawing as it is at one moment, never changed after: the card's side reads it on another thread. Generation:
/// another one after everything was wiped.</summary>
internal sealed record InkSheet(InkPatch[] Patches, string[] Bones, int Generation) {
    /// <summary>How many bones a drawing can have.</summary>
    internal const int BoneSlots = 256;
}

/// <summary>What's been drawn on your own body, stroke by stroke.</summary>
internal sealed class InkDrawing {
    private const int PointsMost = 4000;
    private const float CellSize = 0.08f;   // (m: up close, about as much of the screen as the renderer draws sharp)

    private readonly List<InkPoint> points = new();
    private readonly List<bool> joined = new();    // (a line comes from the point before)
    private readonly List<int> strokes = new();    // (where in the points each press of the button began)
    private readonly List<string> bones = new();   // (only grows until all's wiped: the places in it hold for a mesh that's still shown)
    private readonly Dictionary<long, List<int>> cells = new();   // (which points are in which)
    private readonly Dictionary<long, InkPatch> patches = new();  // (those still as their cell is)
    private int generation;
    private InkSheet? sheet;

    internal bool Full => points.Count >= PointsMost;

    /// <summary>A bone's place in this drawing's list, put there if it's new. -1: no room.</summary>
    internal int BoneSlot(string name) {
        var slot = bones.IndexOf(name);
        if(slot >= 0 || bones.Count >= InkSheet.BoneSlots) return slot;
        bones.Add(name);
        return bones.Count - 1;
    }

    /// <summary>The name of the bone in that place of the list.</summary>
    internal string Bone(int slot) => bones[slot];

    /// <summary>The button's down again: what's added from here on is taken back together.</summary>
    internal void Begin() {
        if(strokes.Count == 0 || strokes[^1] != points.Count) strokes.Add(points.Count);
    }

    internal void Add(InkPoint point, bool join) {
        if(Full) return;
        var cell = CellOf(point.At);
        if(!cells.TryGetValue(cell, out var inIt)) cells[cell] = inIt = new();
        inIt.Add(points.Count);
        joined.Add(join && points.Count > 0);
        points.Add(point);
        Changed(cell);
    }

    /// <summary>The last stroke taken back.</summary>
    internal void Undo() {
        // (a press that left nothing is no stroke)
        while(strokes.Count > 0 && strokes[^1] >= points.Count) strokes.RemoveAt(strokes.Count - 1);
        if(strokes.Count == 0) return;
        var from = strokes[^1];
        strokes.RemoveAt(strokes.Count - 1);
        for(var i = points.Count - 1; i >= from; i--) {
            var cell = CellOf(points[i].At);
            var inIt = cells[cell];
            inIt.RemoveAt(inIt.Count - 1);
            if(inIt.Count == 0) cells.Remove(cell);
            Changed(cell);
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
        foreach(var (cell, inIt) in cells) {
            if(!patches.TryGetValue(cell, out var patch)) patches[cell] = patch = PatchOf(cell, inIt);
            all[n++] = patch;
        }
        return sheet = new(all, bones.ToArray(), generation);
    }

    private InkPatch PatchOf(long cell, List<int> inIt) {
        var lines = new InkLine[inIt.Count];
        for(var i = 0; i < lines.Length; i++) lines[i] = new(joined[inIt[i]] ? points[inIt[i] - 1] : null, points[inIt[i]]);
        return new(cell, lines);
    }

    private void Changed(long cell) {
        patches.Remove(cell);
        sheet = null;
    }

    private static long CellOf(Vector3 at) =>
        ((long)MathF.Floor(at.X / CellSize) & 0xFFFFF) | (((long)MathF.Floor(at.Y / CellSize) & 0xFFFFF) << 20) | (((long)MathF.Floor(at.Z / CellSize) & 0xFFFFF) << 40);
}
