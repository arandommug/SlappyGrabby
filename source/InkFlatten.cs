using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>A drawing laid out flat as a picture, clear where nothing was drawn, cut to what there is.</summary>
internal static class InkFlatten {
    private const int Most = 1024;   // (dots along the longer side)
    private const float SkinDot = 0.001f;   // (m)

    /// <summary>The paint on one wall, seen straight on. Null: none there.</summary>
    internal static InkImage? Wall(InkWall wall) {
        if(wall.Tiles.Count == 0) return null;
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
        foreach(var (x, y) in wall.Tiles.Keys) (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
        int wide = (x1 - x0 + 1) * InkTile.Side, high = (y1 - y0 + 1) * InkTile.Side;
        // (paint far apart on one wall: read at every other dot, or fewer)
        var step = Math.Max(1, (Math.Max(wide, high) + Most * 2 - 1) / (Most * 2));
        var image = new InkImage(wide / step, high / step);
        foreach(var ((x, y), tile) in wall.Tiles) {
            int left = (x - x0) * InkTile.Side, bottom = (y - y0) * InkTile.Side;
            for(var row = 0; row < InkTile.Side; row += step)
                for(var column = 0; column < InkTile.Side; column += step) {
                    // (a wall's rows go up, a picture's down)
                    int px = (left + column) / step, py = image.Height - 1 - (bottom + row) / step;
                    if(px < image.Width && py >= 0) Array.Copy(tile.Paint, (row * InkTile.Side + column) * 4, image.Pixels, (py * image.Width + px) * 4, 4);
                }
        }
        return image.Trimmed()?.Shrunk(Most);
    }

    /// <summary>What's drawn on you on the side last drawn on, seen straight on, upright as you stand at rest.</summary>
    internal static InkImage? Skin(InkDrawing drawing) {
        var lines = new List<InkLine>(drawing.Lines());
        if(lines.Count == 0) return null;
        // (the side: as the newest ink faces)
        var facing = Vector3.Zero;
        for(var i = lines.Count - 1; i >= 0 && i >= lines.Count - 40; i--) facing += lines[i].To.Normal;
        facing = facing.LengthSquared() > 1e-6f ? Vector3.Normalize(facing) : lines[^1].To.Normal;
        var up = Vector3.UnitY - facing * facing.Y;
        up = up.LengthSquared() > 0.05f ? Vector3.Normalize(up) : Vector3.Normalize(-Vector3.UnitZ + facing * facing.Z);
        var right = Vector3.Cross(up, facing);
        lines.RemoveAll(line => Vector3.Dot(line.To.Normal, facing) < 0.2f);
        if(lines.Count == 0) return null;

        Vector2 Flat(in InkPoint point) => new(Vector3.Dot(point.At, right), -Vector3.Dot(point.At, up));
        Vector2 least = new(float.MaxValue), most = new(float.MinValue);
        var thickest = 0f;
        foreach(var line in lines) {
            var at = Flat(line.To);
            (least, most) = (Vector2.Min(least, at), Vector2.Max(most, at));
            thickest = MathF.Max(thickest, line.To.Half);
        }
        least -= new Vector2(thickest + 0.002f);
        most += new Vector2(thickest + 0.002f);
        var dot = MathF.Max(SkinDot, MathF.Max(most.X - least.X, most.Y - least.Y) / Most);
        var image = new InkImage(Math.Max(1, (int)MathF.Ceiling((most.X - least.X) / dot)), Math.Max(1, (int)MathF.Ceiling((most.Y - least.Y) / dot)));
        foreach(var line in lines) {
            var to = (Flat(line.To) - least) / dot;
            var from = line.From is { } start ? (Flat(start) - least) / dot : to;
            image.Line(from, to, line.To.Half / dot, line.To.Colour, line.To.Opacity, line.To.Soft);
        }
        return image.Trimmed();
    }
}
