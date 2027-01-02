using System;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>What a stroke paints with. Colour: red in the low byte. Radius: in dots of paint. Softness: how much of the
/// radius fades out, 0 to 1. Erase: paint is taken off instead.</summary>
internal readonly record struct InkDab(uint Colour, float Radius, float Softness, float Opacity, bool Erase);

/// <summary>Where a picture is put down flat, in dots of paint: its middle, which ways are its right and its up, how big it is
/// and how see-through.</summary>
internal readonly record struct InkSpot(Vector2 Centre, Vector2 Right, Vector2 Up, Vector2 Size, float Opacity) {
    /// <summary>The place in the picture (0 to 1 from its top left) that lies on a dot. False: the picture isn't on it.</summary>
    internal bool Place(Vector2 dot, out float u, out float v) {
        var from = dot - Centre;
        u = Vector2.Dot(from, Right) / Size.X + 0.5f;
        v = 0.5f - Vector2.Dot(from, Up) / Size.Y;
        return u is >= 0 and < 1 && v is >= 0 and < 1;
    }
}

/// <summary>A round brush drawn along a straight line on a square of paint, and a picture pressed onto one. A stroke covers
/// each dot once, as far as the nearest it came: going back over itself doesn't darken it.</summary>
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

    /// <summary>Would a picture put down there come onto the square at <paramref name="corner"/>? Looked at every few dots.</summary>
    internal static bool Reaches(in InkSpot spot, Vector2 corner, InkImage image) {
        const int apart = 2;
        for(var y = apart / 2; y < InkTile.Side; y += apart)
            for(var x = apart / 2; x < InkTile.Side; x += apart)
                if(spot.Place(corner + new Vector2(x, y), out var u, out var v) && image.Sample(u, v).W > 0) return true;
        return false;
    }

    /// <summary>A picture pressed onto a square of paint, over what's there.</summary>
    /// <param name="corner">The square's own corner, in the dots <paramref name="spot"/> is given in.</param>
    internal static void Press(InkTile tile, Vector2 corner, in InkSpot spot, InkImage image, bool glows = false) {
        var changed = false;
        for(var y = 0; y < InkTile.Side; y++)
            for(var x = 0; x < InkTile.Side; x++) {
                if(!spot.Place(corner + new Vector2(x + 0.5f, y + 0.5f), out var u, out var v)) continue;
                var dot = image.Sample(u, v) * spot.Opacity;
                if(dot.W < 0.5f) continue;
                var at = (y * InkTile.Side + x) * 4;
                var keep = 1 - dot.W / 255f;
                var paint = tile.Paint;
                paint[at] = (byte)(dot.X + paint[at] * keep + 0.5f);
                paint[at + 1] = (byte)(dot.Y + paint[at + 1] * keep + 0.5f);
                paint[at + 2] = (byte)(dot.Z + paint[at + 2] * keep + 0.5f);
                paint[at + 3] = (byte)(dot.W + paint[at + 3] * keep + 0.5f);
                var shine = InkTile.Bytes + y * InkTile.Side + x;
                paint[shine] = (byte)((glows ? dot.W : 0) + paint[shine] * keep + 0.5f);
                changed = true;
            }
        if(changed) tile.Changed();
    }

    /// <summary>A puff of spray: droplets of a dot each, scattered thick in the middle and thin at the edge, laid over what's
    /// there, so holding it there builds it up.</summary>
    /// <param name="flow">How much of the middle it covers, about: 1 is all of it.</param>
    internal static void Spray(InkTile tile, Vector2 centre, float radius, float flow, uint colour, Random random) {
        int x0 = Math.Max(0, (int)(centre.X - radius)), x1 = Math.Min(InkTile.Side - 1, (int)(centre.X + radius));
        int y0 = Math.Max(0, (int)(centre.Y - radius)), y1 = Math.Min(InkTile.Side - 1, (int)(centre.Y + radius));
        var changed = false;
        for(var y = y0; y <= y1; y++)
            for(var x = x0; x <= x1; x++) {
                var near = 1 - Vector2.DistanceSquared(new(x + 0.5f, y + 0.5f), centre) / (radius * radius);
                // (a droplet covers half a dot, on the whole)
                if(near <= 0 || random.NextSingle() >= 2 * flow * near * near * near) continue;
                var share = 0.25f + 0.5f * random.NextSingle();
                var keep = 1 - share;
                var at = (y * InkTile.Side + x) * 4;
                var paint = tile.Paint;
                for(var k = 0; k < 3; k++) paint[at + k] = (byte)((colour >> (k * 8) & 255) * share + paint[at + k] * keep + 0.5f);
                paint[at + 3] = (byte)(255 * share + paint[at + 3] * keep + 0.5f);
                var shine = InkTile.Bytes + y * InkTile.Side + x;
                paint[shine] = (byte)(((colour & InkStyle.Neon) != 0 ? 255 * share : 0) + paint[shine] * keep + 0.5f);
                changed = true;
            }
        if(changed) tile.Changed();
    }

    // (premultiplied: paint laid over what was there, or that much of what was there taken off)
    private static void Lay(byte[] paint, byte[] before, int at, float share, in InkDab dab) {
        var keep = 1 - share;
        var shine = InkTile.Bytes + at / 4;
        paint[shine] = (byte)((!dab.Erase && (dab.Colour & InkStyle.Neon) != 0 ? 255 * share : 0) + before[shine] * keep + 0.5f);
        if(dab.Erase) {
            for(var k = 0; k < 4; k++) paint[at + k] = (byte)(before[at + k] * keep + 0.5f);
            return;
        }
        for(var k = 0; k < 3; k++) paint[at + k] = (byte)((dab.Colour >> (k * 8) & 255) * share + before[at + k] * keep + 0.5f);
        paint[at + 3] = (byte)(255 * share + before[at + 3] * keep + 0.5f);
    }
}
