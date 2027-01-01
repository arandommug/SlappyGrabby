using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>All that's drawn: dots on your skin and paint on the things round you, with the order the strokes came in.</summary>
internal sealed class InkBook {
    private readonly List<(int Stroke, bool OnSkin)> done = new();
    private int stroke;

    internal InkDrawing Skin { get; } = new();
    internal InkPaint Walls { get; } = new();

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

    /// <summary>The brush at a spot of a thing.</summary>
    internal void Paint(Vector3 at, Vector3 normal, InkStyle style, bool join) {
        if(Walls.Paint(at, normal, style, join)) Note(false);
    }

    // (true: the first of this stroke there)
    private bool Note(bool onSkin) {
        if(done.Count > 0 && done[^1] == (stroke, onSkin)) return false;
        done.Add((stroke, onSkin));
        return true;
    }

    /// <summary>The last stroke taken back.</summary>
    internal void Undo() {
        if(done.Count == 0) return;
        var last = done[^1].Stroke;
        while(done.Count > 0 && done[^1].Stroke == last) {
            if(done[^1].OnSkin) Skin.Undo();
            else Walls.Undo();
            done.RemoveAt(done.Count - 1);
        }
    }

    internal void Clear() {
        done.Clear();
        Skin.Clear();
        Walls.Clear();
    }

    /// <summary>Somewhere else now: what was on things there is gone.</summary>
    internal void ClearThings() {
        done.RemoveAll(one => !one.OnSkin);
        Walls.Clear();
    }
}
