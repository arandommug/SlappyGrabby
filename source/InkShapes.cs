using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>The way a pen goes to draw a shape dragged out on the screen from one place to another, in steps short enough for the
/// line to follow what it's drawn on. One unbroken way each.</summary>
internal static class InkShapes {
    private const float Step = 7f;   // (pixels)
    private const float Barb = 0.45f;   // (rad: an arrow head's sides, off its shaft)

    internal static List<Vector2> Way(InkTool tool, Vector2 from, Vector2 to) {
        var way = new List<Vector2> { from };
        switch(tool) {
            case InkTool.Line:
                Along(way, to);
                break;
            case InkTool.Box:
                Along(way, new(to.X, from.Y));
                Along(way, to);
                Along(way, new(from.X, to.Y));
                Along(way, from);
                break;
            case InkTool.Circle:
                Round(way, (from + to) / 2, Vector2.Abs(to - from) / 2);
                break;
            case InkTool.Arrow:
                Along(way, to);
                var back = from - to;
                var head = Math.Min(back.Length() * 0.35f, 60f);
                if(back.LengthSquared() < 1) break;
                back = Vector2.Normalize(back) * head;
                Along(way, to + Turned(back, Barb));
                Along(way, to);
                Along(way, to + Turned(back, -Barb));
                break;
        }
        return way;
    }

    private static void Along(List<Vector2> way, Vector2 to) {
        var from = way[^1];
        var steps = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(from, to) / Step));
        for(var i = 1; i <= steps; i++) way.Add(Vector2.Lerp(from, to, i / (float)steps));
    }

    // (the oval that fills the box dragged out, from its left)
    private static void Round(List<Vector2> way, Vector2 centre, Vector2 radius) {
        var steps = Math.Clamp((int)MathF.Ceiling(MathF.Tau * MathF.Max(radius.X, radius.Y) / Step), 12, 400);
        way.Clear();
        for(var i = 0; i <= steps; i++) {
            var (sin, cos) = MathF.SinCos(MathF.PI + i * MathF.Tau / steps);
            way.Add(centre + new Vector2(cos * radius.X, sin * radius.Y));
        }
    }

    private static Vector2 Turned(Vector2 v, float angle) {
        var (sin, cos) = MathF.SinCos(angle);
        return new(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }
}
