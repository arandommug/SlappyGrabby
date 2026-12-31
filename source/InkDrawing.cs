using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>One dot of ink as it sits on the body at rest: where, which way the skin faces there, and the bones that carry it
/// (places in the drawing's own list of bones), with how much each does.</summary>
internal readonly record struct InkPoint(Vector3 At, Vector3 Normal, int[] Bones, float[] Weights);

/// <summary>The drawing as it is at one moment, never changed after: the card's side reads it on another thread. Joined: a
/// line goes from the point before to this one. Generation: another one after everything was wiped.</summary>
internal sealed record InkSheet(InkPoint[] Points, bool[] Joined, string[] Bones, int Generation) {
    /// <summary>How many bones a drawing can have: as many matrices are handed over for it, used or not.</summary>
    internal const int BoneSlots = 256;
}

/// <summary>What's been drawn on your own body, stroke by stroke.</summary>
internal sealed class InkDrawing {
    private const int PointsMost = 4000;

    private readonly List<InkPoint> points = new();
    private readonly List<bool> joined = new();
    private readonly List<int> strokes = new();    // (where in the points each press of the button began)
    private readonly List<string> bones = new();   // (only grows until all's wiped: the places in it hold for a mesh that's still shown)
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

    /// <summary>The button's down again: what's added from here on is taken back together.</summary>
    internal void Begin() {
        if(strokes.Count == 0 || strokes[^1] != points.Count) strokes.Add(points.Count);
    }

    internal void Add(InkPoint point, bool join) {
        if(Full) return;
        points.Add(point);
        joined.Add(join && points.Count > 1);
        sheet = null;
    }

    /// <summary>The last stroke taken back.</summary>
    internal void Undo() {
        // (a press that left nothing is no stroke)
        while(strokes.Count > 0 && strokes[^1] >= points.Count) strokes.RemoveAt(strokes.Count - 1);
        if(strokes.Count == 0) return;
        var from = strokes[^1];
        strokes.RemoveAt(strokes.Count - 1);
        points.RemoveRange(from, points.Count - from);
        joined.RemoveRange(from, joined.Count - from);
        sheet = null;
    }

    internal void Clear() {
        if(points.Count == 0 && bones.Count == 0) return;
        points.Clear();
        joined.Clear();
        strokes.Clear();
        bones.Clear();
        generation++;
        sheet = null;
    }

    /// <summary>The drawing as it is now: the same one until it changes. Null: nothing's drawn.</summary>
    internal InkSheet? Sheet() => points.Count == 0 ? null : sheet ??= new(points.ToArray(), joined.ToArray(), bones.ToArray(), generation);
}
