using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>One flat piece of the world that takes paint: where it lies, and its squares of paint, made where painted.</summary>
internal sealed class InkWall {
    internal const float Dot = 0.00075f;                  // (m: a dot of paint)
    internal const float TileWide = InkTile.Side * Dot;   // (m)
    // (m: how far behind and in front of the flat a surface may be and still show its paint - and, nearer, still be the same wall)
    internal const float Behind = 0.025f, Front = 0.012f;
    private const float SameBehind = 0.015f, SameFront = 0.008f;

    internal InkWall(int id, Vector3 at, Vector3 normal) {
        Id = id;
        Origin = at;
        // (walls and floors are upright and level: the look's tilt isn't held onto)
        if(MathF.Abs(normal.Y) < 0.12f) normal.Y = 0;
        else if(normal.Y > 0.985f) normal = Vector3.UnitY;
        Normal = SafeNormal(normal, Vector3.UnitZ);
        Right = SafeNormal(Vector3.Cross(MathF.Abs(Normal.Y) < 0.9f ? Vector3.UnitY : -Vector3.UnitZ, Normal), Vector3.UnitX);
        Up = Vector3.Cross(Normal, Right);
    }

    internal int Id { get; }
    internal Vector3 Origin { get; }
    internal Vector3 Right { get; }
    internal Vector3 Up { get; }
    internal Vector3 Normal { get; }
    internal Dictionary<(int X, int Y), InkTile> Tiles { get; } = new();

    /// <summary>The spot is part of this wall, near enough to be painted as one with it.</summary>
    internal bool Takes(Vector3 at, Vector3 normal) {
        var off = Vector3.Dot(at - Origin, Normal);
        return off > -SameBehind && off < SameFront && Vector3.Dot(normal, Normal) > 0.85f && Vector3.DistanceSquared(at, Origin) < 400;
    }

    /// <summary>Paint put here would show on the spot.</summary>
    internal bool Shows(Vector3 at) {
        var off = Vector3.Dot(at - Origin, Normal);
        return off > -Behind && off < Front;
    }

    /// <summary>The spot flat on this wall, in dots of paint from its origin.</summary>
    internal Vector2 On(Vector3 at) => new Vector2(Vector3.Dot(at - Origin, Right), Vector3.Dot(at - Origin, Up)) / Dot;

    /// <summary>A square's corner in the world.</summary>
    internal Vector3 Corner((int X, int Y) tile) => Origin + Right * (tile.X * TileWide) + Up * (tile.Y * TileWide);
}
