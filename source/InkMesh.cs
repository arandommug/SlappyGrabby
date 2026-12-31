using System;
using System.Collections.Generic;
using System.Numerics;
using Aftertouch.Render;
using CardVertex = Aftertouch.Render.SkinVertex;

namespace GrabbySlappy;

/// <summary>A drawing made into triangles at rest, for the graphics card to pose: a round dot at each point and a strip between
/// two that are joined, each corner carried by its point's bones.</summary>
internal static unsafe class InkMesh {
    private const float Half = 0.002f;    // (m: half a line's width)
    private const float Lift = 0.0015f;   // (m: off the skin, so it isn't lost in it)
    private const int Round = 8;          // (a dot's corners)

    internal static (CardVertex[] Vertices, int[] Indices) Build(InkSheet sheet) {
        var vertices = new List<CardVertex>(sheet.Points.Length * (Round + 5));
        var indices = new List<int>(sheet.Points.Length * (Round + 2) * 3);
        for(var i = 0; i < sheet.Points.Length; i++) {
            var point = sheet.Points[i];
            var centre = vertices.Count;
            var at = point.At + point.Normal * Lift;
            var across = Vector3.Normalize(Vector3.Cross(point.Normal, MathF.Abs(point.Normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
            var up = Vector3.Cross(point.Normal, across);
            vertices.Add(Corner(point, at));
            for(var k = 0; k < Round; k++) {
                var (sin, cos) = MathF.SinCos(k * MathF.Tau / Round);
                vertices.Add(Corner(point, at + (across * cos + up * sin) * Half));
                indices.Add(centre); indices.Add(centre + 1 + k); indices.Add(centre + 1 + (k + 1) % Round);
            }
            if(!sheet.Joined[i]) continue;
            var before = sheet.Points[i - 1];
            var from = before.At + before.Normal * Lift;
            var side = Vector3.Cross(at - from, point.Normal + before.Normal);
            if(side.LengthSquared() < 1e-14f) continue;
            side = Vector3.Normalize(side) * Half;
            var first = vertices.Count;
            vertices.Add(Corner(before, from - side));
            vertices.Add(Corner(before, from + side));
            vertices.Add(Corner(point, at + side));
            vertices.Add(Corner(point, at - side));
            indices.Add(first); indices.Add(first + 1); indices.Add(first + 2);
            indices.Add(first); indices.Add(first + 2); indices.Add(first + 3);
        }
        return (vertices.ToArray(), indices.ToArray());
    }

    private static CardVertex Corner(in InkPoint point, Vector3 at) {
        var made = new CardVertex { RestA = at, Opacity = 1f };
        for(var k = 0; k < point.Bones.Length && k < CardVertex.MaxWeights; k++) {
            made.BonesA[k] = (byte)point.Bones[k];
            made.WeightsA[k] = point.Weights[k];
        }
        return made;
    }
}
