using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace GrabbySlappy;

/// <summary>The line round what you can reach of a surface: where your reach's ball cuts its plane.</summary>
internal sealed class InkOutline(InkReach reach) {
    private const int Sides = 72;

    /// <summary>(UI) drawn for this frame. Nothing when the whole of it is out of reach.</summary>
    internal void Draw(Vector3 at, Vector3 normal, uint colour, float thick) {
        if(!reach.Round(out var chest, out var far)) return;
        var off = Vector3.Dot(chest - at, normal);
        if(MathF.Abs(off) >= far) return;
        var centre = chest - normal * off;
        var radius = MathF.Sqrt(far * far - off * off);
        var across = SafeNormal(Vector3.Cross(normal, MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX), Vector3.UnitX);
        var up = Vector3.Cross(normal, across);
        var list = ImGui.GetForegroundDrawList();
        Vector2 last = default;
        var had = false;
        for(var i = 0; i <= Sides; i++) {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / Sides);
            // (a part behind the camera is left open)
            var seen = GameGui.WorldToScreen(centre + (across * cos + up * sin) * radius, out var on);
            if(seen && had) list.AddLine(last, on, colour, thick);
            (last, had) = (on, seen);
        }
    }
}
