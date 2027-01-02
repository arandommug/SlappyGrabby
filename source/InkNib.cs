using System;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>Where the marker's tip lands: a dot of a line, a rub, or a puff of spray left at the spot.</summary>
internal sealed class InkNib(InkBook book, InkStyle style, InkMist mist) {
    private const float SkinJoin = 0.05f, ThingJoin = 0.2f;   // (m: further apart than this, no line: it'd cut across)

    private Vector3? last;   // (the stroke's last dot)

    /// <summary>Where it last touched. Null: nowhere that took anything.</summary>
    internal InkTip? Tip { get; private set; }

    internal void Begin() => (last, Tip) = (null, null);

    /// <summary>The line is broken here: the next dot starts afresh.</summary>
    internal void Lift() => last = null;

    internal void Skin(in InkPoint point) {
        // (a full drawing takes no more: your arm isn't to make out it does)
        if(book.Skin.Full && !style.Erasing) {
            Tip = null;
            return;
        }
        Tip = new(point, default, default);
        if(style.Erasing) book.Rub(point, style.Half);
        else if(Far(point.At, SkinJoin, out var join)) book.Add(point, join);
    }

    /// <summary>The spray can on your skin, aimed at a place on the screen.</summary>
    internal void Mist(Vector2 spot, int without) {
        if(book.Skin.Full) Tip = null;
        else if(mist.Skin(spot, without) is { } aimed) Tip = new(aimed, default, default);
    }

    internal void Thing(Vector3 at, Vector3 normal) {
        Tip = book.Walls.Full && !style.Erasing ? null : new(null, at, normal);
        if(style.Tool == InkTool.Spray) {
            mist.Thing(at, normal, last is { } had && Vector3.Distance(had, at) <= ThingJoin ? had : null);
            last = at;
        } else if(Far(at, ThingJoin, out var join)) book.Paint(at, normal, style, join);
    }

    // (far enough from the last dot for another. join: near enough for a line between)
    private bool Far(Vector3 at, float joinMost, out bool join) {
        var apart = last is { } had ? Vector3.Distance(had, at) : float.MaxValue;
        join = apart <= joinMost;
        if(last != null && apart < MathF.Max(0.002f, style.Half * 0.6f)) return false;
        last = at;
        return true;
    }
}
