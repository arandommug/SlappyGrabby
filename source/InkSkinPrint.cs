using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>A dot of a printed picture: the triangle of skin it lies on, where on it, and its colour (red in the low byte).</summary>
internal readonly record struct InkSpeck(int Tri, Vector3 Bary, uint Colour);

/// <summary>Dots laid onto a mesh at rest, straight down onto the surface from where they're put: a picture as a grid of them,
/// or a few scattered.</summary>
internal static class InkSkinPrint {
    private const int Across = 80;             // (dots along the longer side)
    private const float LeastCell = 0.0012f;   // (m)
    private const float Deep = 0.06f;          // (m: a surface further above or below the middle's flat isn't printed on)

    /// <param name="normal">Out of the skin where it's put, towards who's looking; <paramref name="up"/>: the picture's top.</param>
    /// <param name="side">1, or -1 for a sheet seen from behind.</param>
    /// <returns>The dots, and half a dot's width (m).</returns>
    internal static (List<InkSpeck> Specks, float Half) Print(SurfaceMesh mesh, Vector3 centre, Vector3 normal, Vector3 up, int side, InkImage image, float wide) {
        var high = wide * image.Height / image.Width;
        var cell = MathF.Max(MathF.Max(wide, high) / Across, LeastCell);
        int columns = Math.Max(1, (int)MathF.Round(wide / cell)), rows = Math.Max(1, (int)MathF.Round(high / cell));
        var found = new (int Tri, Vector3 Bary, float Depth)[columns * rows];
        Array.Fill(found, (-1, default, Deep));
        var right = Vector3.Cross(up, normal);
        var reach = new Vector2(wide, high).Length() / 2 + 0.06f;

        Vector3 Flat(Vector3 at) => new((Vector3.Dot(at - centre, right) / wide + 0.5f) * columns,
            (0.5f - Vector3.Dot(at - centre, up) / high) * rows, Vector3.Dot(at - centre, normal));

        for(var tri = 0; tri * 3 + 2 < mesh.Tri.Length; tri++)
            if(Near(mesh, tri, centre, normal, side, reach, out var a, out var b, out var c)) Fill(found, columns, rows, tri, Flat(a), Flat(b), Flat(c));

        var specks = new List<InkSpeck>();
        var picture = image.Shrunk(Math.Max(columns, rows) * 2);
        for(var row = 0; row < rows; row++)
            for(var column = 0; column < columns; column++) {
                var (tri, bary, _) = found[row * columns + column];
                if(tri < 0) continue;
                var colour = picture.Sample((column + 0.5f) / columns, (row + 0.5f) / rows);
                if(colour.W >= 128) specks.Add(new(tri, bary, Banded(colour)));
            }
        return (specks, cell * 0.72f);   // (dots that overlap, so none of the skin shows between them)
    }

    /// <summary>Where on the mesh each of a few spots lies, given across the flat at <paramref name="centre"/> (m).
    /// Tri -1: it's off the skin.</summary>
    internal static void Drop(SurfaceMesh mesh, Vector3 centre, Vector3 normal, int side, ReadOnlySpan<Vector2> spots, Span<(int Tri, Vector3 Bary)> found) {
        var right = Vector3.Normalize(Vector3.Cross(MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, normal));
        var up = Vector3.Cross(normal, right);
        Span<float> depths = stackalloc float[spots.Length];
        depths.Fill(Deep);
        var reach = 0f;
        foreach(var spot in spots) reach = MathF.Max(reach, spot.Length());
        for(var i = 0; i < spots.Length; i++) found[i] = (-1, default);

        Vector3 Flat(Vector3 at) => new(Vector3.Dot(at - centre, right), Vector3.Dot(at - centre, up), Vector3.Dot(at - centre, normal));

        for(var tri = 0; tri * 3 + 2 < mesh.Tri.Length; tri++) {
            if(!Near(mesh, tri, centre, normal, side, reach + 0.06f, out var a, out var b, out var c)) continue;
            Vector3 flatA = Flat(a), flatB = Flat(b), flatC = Flat(c);
            var area = (flatB.X - flatA.X) * (flatC.Y - flatA.Y) - (flatC.X - flatA.X) * (flatB.Y - flatA.Y);
            for(var i = 0; i < spots.Length; i++) {
                if(!Under(spots[i], flatA, flatB, flatC, area, out var bary, out var depth) || MathF.Abs(depth) >= MathF.Abs(depths[i])) continue;
                (depths[i], found[i]) = (depth, (tri, bary));
            }
        }
    }

    // (a triangle near enough and facing the right way to be printed on)
    private static bool Near(SurfaceMesh mesh, int tri, Vector3 centre, Vector3 normal, int side, float reach, out Vector3 a, out Vector3 b, out Vector3 c) {
        a = mesh.Rest[mesh.Tri[tri * 3]];
        b = c = default;
        if(Vector3.DistanceSquared(a, centre) > reach * reach) return false;
        b = mesh.Rest[mesh.Tri[tri * 3 + 1]];
        c = mesh.Rest[mesh.Tri[tri * 3 + 2]];
        var facing = Vector3.Cross(b - a, c - a) * side;
        return Vector3.Dot(facing, normal) > 0.15f * facing.Length();
    }

    // (does a spot lie on a triangle seen straight down (x, y flat; z above it), and where on it)
    private static bool Under(Vector2 spot, Vector3 a, Vector3 b, Vector3 c, float area, out Vector3 bary, out float depth) {
        (bary, depth) = (default, 0);
        if(MathF.Abs(area) < 1e-12f) return false;
        var v = ((spot.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (spot.Y - a.Y)) / area;
        var w = ((b.X - a.X) * (spot.Y - a.Y) - (spot.X - a.X) * (b.Y - a.Y)) / area;
        var u = 1 - v - w;
        if(u < -0.001f || v < -0.001f || w < -0.001f) return false;
        (bary, depth) = (new(u, v, w), u * a.Z + v * b.Z + w * c.Z);
        return true;
    }

    // (the dots of the grid a triangle covers, seen straight down: the surface nearest the middle's flat is kept)
    private static void Fill((int Tri, Vector3 Bary, float Depth)[] found, int columns, int rows, int tri, Vector3 a, Vector3 b, Vector3 c) {
        var area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
        int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)))), x1 = Math.Min(columns - 1, (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X))));
        int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)))), y1 = Math.Min(rows - 1, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
        for(var y = y0; y <= y1; y++)
            for(var x = x0; x <= x1; x++) {
                if(!Under(new(x + 0.5f, y + 0.5f), a, b, c, area, out var bary, out var depth)) continue;
                if(MathF.Abs(depth) < MathF.Abs(found[y * columns + x].Depth)) found[y * columns + x] = (tri, bary, depth);
            }
    }

    // (each colour is drawn by itself: a picture's many shades are brought down to five a channel)
    private static uint Banded(Vector4 premultiplied) {
        uint Band(float part) => (uint)(MathF.Round(Math.Clamp(part / premultiplied.W, 0, 1) * 4) * 255 / 4 + 0.5f);
        return Band(premultiplied.X) | Band(premultiplied.Y) << 8 | Band(premultiplied.Z) << 16;
    }
}
