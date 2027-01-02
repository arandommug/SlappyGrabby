using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace GrabbySlappy;

/// <summary>What's about to be drawn, shown on the screen: the cursor as wide as it draws, the shape being dragged out, or the
/// stamp under the mouse.</summary>
internal sealed class InkPreview(InkStyle style, InkStampShelf shelf, Func<nint> self, Func<float> uiScale) {
    private Vector3? ruler;   // (a spot as far off as what's under the mouse: the last told, your skin isn't looked at in a stroke)

    /// <summary>A ring as wide as the tool draws there, and the tool's icon by it.</summary>
    /// <param name="near">A spot in the world about as far away as what's under the mouse. Null: as before.</param>
    /// <returns>The ring's radius, pixels.</returns>
    internal float Cursor(Vector2 mouse, Vector3? near, uint colour) {
        ruler = near ?? ruler;
        var scale = uiScale();
        // (a stamp shows its own size)
        var ring = style.Tool == InkTool.Stamp ? 5 * scale : MathF.Max(2, Pixels(ruler, style.Reach) ?? 5 * scale);
        var draw = ImGui.GetForegroundDrawList();
        draw.AddCircle(mouse, ring + 1.5f, 0x80000000, 0, 1f);
        draw.AddCircle(mouse, ring, colour, 0, 1.5f);
        var icon = InkStyle.IconOf(style.Tool).ToIconString();
        ImGui.PushFont(UiBuilder.IconFont);
        try {
            var by = mouse + new Vector2(ring * 0.71f + 13 * scale) - ImGui.CalcTextSize(icon) / 2;
            draw.AddText(by + Vector2.One, 0xCC000000, icon);
            draw.AddText(by, 0xFFFFFFFF, icon);
        } finally {
            ImGui.PopFont();
        }
        return ring;
    }

    internal void Shape(Vector2 from, Vector2 to) {
        var draw = ImGui.GetForegroundDrawList();
        var way = InkShapes.Way(style.Tool, from, to);
        var colour = 0xC0000000 | style.Packed;
        for(var i = 1; i < way.Count; i++) draw.AddLine(way[i - 1], way[i], colour, 2f);
    }

    internal void Stamp(Vector2 mouse) {
        if(Pixels(ruler, style.StampWide) is not { } wide) return;
        var (sin, cos) = MathF.SinCos(style.StampTurn * MathF.PI / 180);
        Vector2 At(float x, float y) => mouse + new Vector2(x * cos + y * sin, x * sin - y * cos) * wide;

        var draw = ImGui.GetForegroundDrawList();
        var loops = InkStampArt.Loops(style.Stamp);
        var colour = 0xC0000000 | style.Packed;
        foreach(var loop in loops)
            for(int i = 0, j = loop.Length - 1; i < loop.Length; j = i++) draw.AddLine(At(loop[j].X, loop[j].Y), At(loop[i].X, loop[i].Y), colour, 2f);
        if(loops.Length > 0) return;
        foreach(var stamp in shelf.Stamps) {
            if(stamp.Id != style.Stamp || stamp.File == null) continue;
            var picture = Textures.GetFromFileAbsolute(stamp.File).GetWrapOrEmpty();
            var high = 0.5f * picture.Height / MathF.Max(1, picture.Width);
            draw.AddImageQuad(picture.Handle, At(-0.5f, high), At(0.5f, high), At(0.5f, -high), At(-0.5f, -high),
                Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY, 0xA0FFFFFF);
        }
    }

    // (how many pixels that many metres come to, there)
    private float? Pixels(Vector3? near, float metres) {
        if(near is not { } at) {
            if(!Root(self(), out var me, out _, out _)) return null;
            at = me + Vector3.UnitY;
        }
        if(!CameraPosition(out var camera)) return null;
        var across = SafeNormal(Vector3.Cross(at - camera, Vector3.UnitY), Vector3.UnitX);
        return GameGui.WorldToScreen(at, out var from) && GameGui.WorldToScreen(at + across * metres, out var to) ? Vector2.Distance(from, to) : null;
    }
}
