using System;

namespace GrabbySlappy;

/// <summary>A square of paint as it was at one moment, never changed after: the card's side reads it on another thread.</summary>
internal sealed record InkTileImage(byte[] Pixels);

/// <summary>One square of paint (premultiplied red, green, blue, alpha, a byte each, then how much of each dot glows, a byte
/// each and times its alpha too): painted here, copied out for the graphics card.</summary>
internal sealed class InkTile {
    internal const int Side = 256;
    internal const int Bytes = Side * Side * 4;        // (the colours; the glow follows them)
    private const int All = Bytes + Side * Side;

    private byte[]? spare;   // (the copy before the one shown: written into next, so a stroke makes no rubbish)
    private InkTileImage? shown;
    private bool dirty = true;
    private int stroke;

    internal byte[] Paint { get; } = new byte[All];
    /// <summary>How far the stroke that's painting here has covered each dot.</summary>
    internal byte[]? Cover { get; private set; }
    /// <summary>The paint as it was before that stroke.</summary>
    internal byte[]? Before { get; private set; }

    internal bool HeldBy(int by) => stroke == by && Cover != null;

    /// <summary>A stroke comes here: the paint kept as it is, to paint over and to go back to.</summary>
    internal byte[] Hold(int by) {
        stroke = by;
        Cover = new byte[Side * Side];
        return Before = (byte[])Paint.Clone();
    }

    /// <summary>The paint as it was, put back.</summary>
    internal void Restore(byte[] was) {
        was.CopyTo(Paint, 0);
        dirty = true;
    }

    internal void Changed() => dirty = true;

    internal InkTileImage Image() {
        if(!dirty && shown != null) return shown;
        var into = spare ?? new byte[All];
        Paint.CopyTo(into, 0);
        spare = shown?.Pixels;
        dirty = false;
        return shown = new(into);
    }

    /// <summary>The stroke is over: nothing kept for it.</summary>
    internal void Rest() {
        Cover = Before = null;
        spare = null;
    }
}
