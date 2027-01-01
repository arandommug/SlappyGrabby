using System;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>What a stroke paints with. Colour: red in the low byte. Radius: in dots of paint. Softness: how much of the
/// radius fades out, 0 to 1. Erase: paint is taken off instead.</summary>
internal readonly record struct InkDab(uint Colour, float Radius, float Softness, float Opacity, bool Erase);

/// <summary>A round brush drawn along a straight line on a square of paint. A stroke covers each dot once, as far as the
/// nearest it came: going back over itself doesn't darken it.</summary>
internal static class InkBrush {
    /// <param name="from">Dots of paint from the tile's corner, as is <paramref name="to"/>.</param>
    internal static void Line(InkTile tile, Vector2 from, Vector2 to, in InkDab dab) {
        var reach = dab.Radius + 1;
        var least = Vector2.Min(from, to) - new Vector2(reach);
        var most = Vector2.Max(from, to) + new Vector2(reach);
        int x0 = Math.Max(0, (int)MathF.Floor(least.X)), x1 = Math.Min(InkTile.Side - 1, (int)MathF.Ceiling(most.X));
        int y0 = Math.Max(0, (int)MathF.Floor(least.Y)), y1 = Math.Min(InkTile.Side - 1, (int)MathF.Ceiling(most.Y));
        if(x0 > x1 || y0 > y1 || tile.Cover is not { } cover || tile.Before is not { } before) return;
        var along = to - from;
        var length = along.LengthSquared();
        // (a hard edge is still a dot wide, so it isn't jagged)
        var inner = MathF.Min(dab.Radius * (1 - dab.Softness), dab.Radius - 0.5f);
        var outer = dab.Radius + 0.5f;
        float within = inner * inner, beyond = outer * outer;
        var changed = false;
        for(var y = y0; y <= y1; y++)
            for(var x = x0; x <= x1; x++) {
                // (the cheap noes first: a wide brush goes over the same dots again and again)
                var index = y * InkTile.Side + x;
                if(cover[index] == 255) continue;
                var at = new Vector2(x + 0.5f, y + 0.5f) - from;
                var t = length > 0 ? Math.Clamp(Vector2.Dot(at, along) / length, 0, 1) : 0;
                var far = (at - along * t).LengthSquared();
                if(far >= beyond) continue;
                var share = far <= within ? 1f : PlainMath.SmoothStep((outer - MathF.Sqrt(far)) / (outer - inner));
                var covered = (byte)(share * 255 + 0.5f);
                if(covered <= cover[index]) continue;
                cover[index] = covered;
                Lay(tile.Paint, before, index * 4, covered / 255f * dab.Opacity, dab);
                changed = true;
            }
        if(changed) tile.Changed();
    }

    // (premultiplied: paint laid over what was there, or that much of what was there taken off)
    private static void Lay(byte[] paint, byte[] before, int at, float share, in InkDab dab) {
        var keep = 1 - share;
        if(dab.Erase) {
            for(var k = 0; k < 4; k++) paint[at + k] = (byte)(before[at + k] * keep + 0.5f);
            return;
        }
        for(var k = 0; k < 3; k++) paint[at + k] = (byte)((dab.Colour >> (k * 8) & 255) * share + before[at + k] * keep + 0.5f);
        paint[at + 3] = (byte)(255 * share + before[at + 3] * keep + 0.5f);
    }
}
