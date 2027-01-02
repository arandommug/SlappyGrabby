using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using static GrabbySlappy.Look;

namespace GrabbySlappy;

/// <summary>The stamps as the marker's window shows them: picking one, its size and turn, and your own folder.</summary>
internal sealed class InkStampPanel(InkStyle style, InkStampShelf shelf) {
    private const int InRow = 4;

    internal void Opened() => shelf.Look();

    /// <summary>A drawing saved as a stamp. Null: there was nothing to save.</summary>
    internal void Keep(InkImage? image) => shelf.Keep(image);

    /// <summary>How saving went.</summary>
    internal void Said(float width) {
        if(shelf.Said is not { } said) return;
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        ImGui.TextDisabled(said);
        ImGui.PopTextWrapPos();
    }

    internal void Draw(float width) {
        PanelHeading("Stamps", FontAwesomeIcon.Stamp, width);
        var size = (width - ImGui.GetStyle().ItemSpacing.X * (InRow - 1)) / InRow;
        var n = 0;
        foreach(var stamp in shelf.Stamps) {
            if(n++ % InRow != 0) ImGui.SameLine();
            Tile(stamp, new Vector2(size, size * 0.8f));
        }
        ImGui.PushItemWidth(width - ImGui.CalcTextSize("Strength").X - ImGui.GetStyle().ItemInnerSpacing.X);
        var wide = style.StampWide * 100;
        if(ImGui.SliderFloat("Size", ref wide, InkStyle.SmallestStamp * 100, InkStyle.LargestStamp * 100, "%.0f cm", ImGuiSliderFlags.Logarithmic)) style.Size(wide / 100);
        var turn = style.StampTurn;
        if(ImGui.SliderFloat("Turn", ref turn, -180f, 180f, "%.0f deg")) style.Turn(turn);
        var opacity = style.Opacity * 100;
        if(ImGui.SliderFloat("Strength", ref opacity, 5f, 100f, "%.0f%%")) style.Thin(opacity / 100);
        Tip("On walls and things only.");
        ImGui.PopItemWidth();
        ImGui.TextDisabled("Shift + right drag: turn or size.");
        var half = (width - ImGui.GetStyle().ItemSpacing.X) / 2;
        if(ToolButton("Open folder", FontAwesomeIcon.FolderOpen, half, PanelAccent, hint: "Any PNG you put in here is a stamp.")) PictureFiles.Open(InkStampShelf.Folder);
        ImGui.SameLine();
        if(ToolButton("Reload", FontAwesomeIcon.Sync, half, PanelAccent)) shelf.Look();
        ImGui.Spacing();
    }

    private void Tile(InkStamp stamp, Vector2 size) {
        var at = ImGui.GetCursorScreenPos();
        var lit = style.Stamp == stamp.Id;
        if(ActionTile("inkstamp" + stamp.Id, null, null, size, lit, PanelAccent, PanelSelection)) style.Take(stamp.Id);
        Tip(stamp.Name);
        var draw = ImGui.GetWindowDrawList();
        var middle = at + size / 2;
        var room = MathF.Min(size.X, size.Y) * 0.72f;
        var colour = ImGui.GetColorU32(new Vector4(style.Colour, 1));
        foreach(var loop in InkStampArt.Loops(stamp.Id))
            for(int i = 0, j = loop.Length - 1; i < loop.Length; j = i++)
                draw.AddLine(middle + new Vector2(loop[j].X, -loop[j].Y) * room, middle + new Vector2(loop[i].X, -loop[i].Y) * room, colour, 1.5f);
        if(stamp.File == null) return;
        var picture = Textures.GetFromFileAbsolute(stamp.File).GetWrapOrEmpty();
        var fit = new Vector2(picture.Width, picture.Height) * (room / MathF.Max(1, MathF.Max(picture.Width, picture.Height)));
        draw.AddImage(picture.Handle, middle - fit / 2, middle + fit / 2);
    }
}
