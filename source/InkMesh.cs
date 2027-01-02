using System;
using System.Collections.Generic;
using System.Numerics;
using Aftertouch.Render;
using CardVertex = Aftertouch.Render.SkinVertex;

namespace GrabbySlappy;

/// <summary>A patch of a drawing made into triangles at rest, for the graphics card to pose: a round dot at each point and a
/// strip along each line, each corner carried by its point's bones. The patch gets a short list of bones of its own.</summary>
internal static unsafe class InkMesh {
    private const float Lift = 0.0015f;   // (m: off the skin, so it isn't lost in it)
    private const int Round = 8;          // (a dot's corners)
    /// <summary>The most bones a patch's own list holds: it's too small to reach more.</summary>
    internal const int Bones = 128;

    /// <summary>Used: for each of the mesh's bones that's used, its place in the drawing's list.</summary>
    internal static (CardVertex[] Vertices, int[] Indices, int[] Used) Build(InkPatch patch) {
        var vertices = new List<CardVertex>(patch.Lines.Length * (Round + 5));
        var indices = new List<int>(patch.Lines.Length * (Round + 2) * 3);
        var used = new List<int>();
        foreach(var (before, point) in patch.Lines) {
            var centre = vertices.Count;
            var at = point.At + point.Normal * Lift;
            var across = Vector3.Normalize(Vector3.Cross(point.Normal, MathF.Abs(point.Normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
            var up = Vector3.Cross(point.Normal, across);
            vertices.Add(Corner(point, at, used, point.Opacity));
            for(var k = 0; k < Round; k++) {
                var (sin, cos) = MathF.SinCos(k * MathF.Tau / Round);
                vertices.Add(Corner(point, at + (across * cos + up * sin) * point.Half, used, point.Soft ? 0 : point.Opacity));
                indices.Add(centre); indices.Add(centre + 1 + k); indices.Add(centre + 1 + (k + 1) % Round);
            }
            if(before is not { } start) continue;
            var from = start.At + start.Normal * Lift;
            var side = Vector3.Cross(at - from, point.Normal + start.Normal);
            if(side.LengthSquared() < 1e-14f) continue;
            side = Vector3.Normalize(side) * point.Half;
            var first = vertices.Count;
            vertices.Add(Corner(start, from - side, used, start.Opacity));
            vertices.Add(Corner(start, from + side, used, start.Opacity));
            vertices.Add(Corner(point, at + side, used, point.Opacity));
            vertices.Add(Corner(point, at - side, used, point.Opacity));
            indices.Add(first); indices.Add(first + 1); indices.Add(first + 2);
            indices.Add(first); indices.Add(first + 2); indices.Add(first + 3);
        }
        return (vertices.ToArray(), indices.ToArray(), used.ToArray());
    }

    private static CardVertex Corner(in InkPoint point, Vector3 at, List<int> used, float opacity) {
        var made = new CardVertex { RestA = at, Opacity = opacity };
        for(var k = 0; k < point.Bones.Length && k < CardVertex.MaxWeights; k++) {
            var own = used.IndexOf(point.Bones[k]);
            if(own < 0) {
                own = used.Count < Bones ? used.Count : 0;
                if(used.Count < Bones) used.Add(point.Bones[k]);
            }
            made.BonesA[k] = (byte)own;
            made.WeightsA[k] = point.Weights[k];
        }
        return made;
    }
}
