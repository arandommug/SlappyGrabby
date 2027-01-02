using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>All that's drawn: dots on your skin and paint on the things round you, with the order the strokes came in.</summary>
internal sealed class InkBook {
    private readonly List<(int Stroke, bool OnSkin)> done = new();
    private readonly Stack<(int Stroke, bool OnSkin)> undone = new();
    private int stroke;

    internal InkDrawing Skin { get; } = new();
    internal InkPaint Walls { get; } = new();

    internal bool CanUndo => done.Count > 0;
    internal bool CanRedo => undone.Count > 0;

    /// <summary>The button's down again: what's added from here on is taken back together.</summary>
    internal void Begin() {
        stroke++;
        Walls.Begin();
    }

    /// <summary>A dot on your skin.</summary>
    internal void Add(in InkPoint point, bool join) {
        if(Skin.Full) return;
        if(Note(true)) Skin.Begin();
        Skin.Add(point, join);
        if(Skin.Full) Log.Information("[ink] the drawing on your skin is full");
    }

    /// <summary>The eraser on your skin.</summary>
    internal void Rub(in InkPoint point, float radius) {
        if(!Skin.Touches(point.At, point.Normal, radius)) return;   // (a press that finds nothing is no stroke)
        if(Note(true)) Skin.Begin();
        Skin.Rub(point.At, point.Normal, radius);
    }

    /// <summary>The brush at a spot of a thing.</summary>
    internal void Paint(Vector3 at, Vector3 normal, InkStyle style, bool join) {
        if(Walls.Paint(at, normal, style, join)) Note(false);
    }

    /// <summary>A puff of spray on a thing.</summary>
    internal void Spray(Vector3 at, Vector3 normal, float radius, float flow, uint colour) {
        if(Walls.Spray(at, normal, radius, flow, colour)) Note(false);
    }

    /// <summary>A picture put down on a thing.</summary>
    internal void Paste(Vector3 at, Vector3 normal, Vector3 up, InkImage image, float wide, float opacity, bool glows = false) {
        if(Walls.Paste(at, normal, up, image, wide, opacity, glows)) Note(false);
    }

    // (true: the first of this stroke there. A new stroke: what was taken back can't be done again)
    private bool Note(bool onSkin) {
        if(done.Count > 0 && done[^1] == (stroke, onSkin)) return false;
        done.Add((stroke, onSkin));
        undone.Clear();
        Skin.ForgetUndone();
        Walls.ForgetUndone();
        return true;
    }

    /// <summary>The last stroke taken back.</summary>
    internal void Undo() {
        if(done.Count == 0) return;
        var last = done[^1].Stroke;
        while(done.Count > 0 && done[^1].Stroke == last) {
            if(done[^1].OnSkin) Skin.Undo();
            else Walls.Undo();
            undone.Push(done[^1]);
            done.RemoveAt(done.Count - 1);
        }
        stroke++;   // (what's drawn next isn't part of what's still there)
    }

    /// <summary>The stroke last taken back, done again.</summary>
    internal void Redo() {
        if(!undone.TryPeek(out var next)) return;
        var again = next.Stroke;
        while(undone.TryPeek(out var one) && one.Stroke == again) {
            if(one.OnSkin) Skin.Redo();
            else Walls.Redo();
            done.Add(undone.Pop());
        }
        stroke++;
    }

    internal void Clear() {
        done.Clear();
        undone.Clear();
        Skin.Clear();
        Walls.Clear();
    }

    /// <summary>Somewhere else now: what was on things there is gone.</summary>
    internal void ClearThings() {
        done.RemoveAll(one => !one.OnSkin);
        undone.Clear();
        Skin.ForgetUndone();
        Walls.Clear();
    }
}
