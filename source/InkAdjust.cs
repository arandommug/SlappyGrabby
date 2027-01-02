using System;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>The tool in hand sized by dragging up and down with the right button, a stamp turned by dragging sideways too. A
/// drag does only the one it set off as, and the pointer stays where it began.</summary>
internal sealed class InkAdjust(InkStyle style, MouseOwner mouseOwner, Func<float> uiScale, Func<Func<Vector2>> holdPointer) {
    private const float Slack = 8f;          // (pixels moved before it's told which of the two is meant)
    private const float Clearly = 1.5f;      // (so much further one way than the other says which)
    private const float Degrees = 0.5f;      // (a pixel sideways)
    private const float Doubled = 120f;      // (pixels up to twice as wide)
    private static readonly MouseOwner.Handle Grip = new(MouseOwner.Kind.Stamp, 0, 0);

    private enum Way { Untold, Turn, Size }

    private Way way;
    private bool wasDown;
    private Vector2 gone;     // (how far the mouse has gone since the press)
    private Vector2 origin;   // (how far when it was told which: what's changed is measured from there, so nothing jumps)
    private float had;
    private Func<Vector2>? held;

    /// <summary>Where on the screen the drag began, and the pointer stays. Null: no drag.</summary>
    internal Vector2? At { get; private set; }

    /// <summary>What the drag is doing, to say by it.</summary>
    internal string Says => way switch {
        Way.Turn => $"turned {style.StampTurn:0} deg",
        Way.Size => Stamping ? $"{style.StampWide * 100:0} cm wide" : $"{style.ToolWide:0} mm wide",
        _ => "sideways turns, up and down sizes",
    };

    private bool Stamping => style.Tool == InkTool.Stamp;

    /// <param name="mayBegin">A press of the button now is meant for the stamp.</param>
    internal void Update(Vector2 mouse, bool rightDown, bool mayBegin) {
        var pressed = rightDown && !wasDown;
        wasDown = rightDown;
        if(At == null) {
            if(pressed && mayBegin && mouseOwner.TryTake(Grip, right: true)) Begin(mouse);
            return;
        }
        if(!rightDown || !mouseOwner.Owns(Grip)) {
            Stop();
            return;
        }
        gone += held!();
        if(way == Way.Untold) Tell();
        else if(way == Way.Turn) style.Turn(MathF.IEEERemainder(had + (gone.X - origin.X) * Degrees / uiScale(), 360));
        else style.Resize(had * MathF.Pow(2, (origin.Y - gone.Y) / (Doubled * uiScale())));
    }

    // (only a stamp turns: any other tool's drag sizes from the first pixel)
    private void Begin(Vector2 mouse) {
        At = mouse;
        gone = origin = default;
        held = holdPointer();
        (way, had) = Stamping ? (Way.Untold, 0f) : (Way.Size, style.ToolWide);
    }

    private void Tell() {
        var moved = Vector2.Abs(gone);
        var slack = Slack * uiScale();
        if(moved.Length() < slack) return;
        // (on the slant: waited with, till it's gone far enough that the longer way of the two will do)
        var slanting = moved.X < moved.Y * Clearly && moved.Y < moved.X * Clearly;
        if(slanting && moved.Length() < slack * 3) return;
        way = moved.X >= moved.Y ? Way.Turn : Way.Size;
        origin = gone;
        had = way == Way.Turn ? style.StampTurn : style.ToolWide;
    }

    internal void Stop() {
        if(At == null) return;
        At = null;
        held?.Invoke();   // (what it moved since the last frame)
        held = null;
        mouseOwner.End(Grip);
    }
}
