using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using static GrabbySlappy.Look;
using static GrabbySlappy.Toggles;

namespace GrabbySlappy;

/// <summary>The marker's window, up while it's out: its tools, its colour, what the tool is set to, and what's done with the
/// drawing.</summary>
internal sealed class InkWindow : ZoomWindow {
    private static readonly (InkTool Tool, string Name, string Tip)[] Tools = {
        (InkTool.Brush, "Pen", "Draw freehand."),
        (InkTool.Spray, "Spray", "A soft mist that builds up the longer you hold it."),
        (InkTool.Eraser, "Eraser", "Rub out, on yourself or on things."),
        (InkTool.Stamp, "Stamp", "Click to put a stamp down."),
        (InkTool.Line, "Line", "Drag from one end to the other."),
        (InkTool.Box, "Box", "Drag from corner to corner."),
        (InkTool.Circle, "Circle", "Drag across the box it fills."),
        (InkTool.Arrow, "Arrow", "Drag from its tail to its point."),
    };

    private static readonly Vector3[] Colours = {
        new(0.95f, 0.05f, 0.35f), new(0.86f, 0.05f, 0.05f), new(1f, 0.45f, 0.05f), new(1f, 0.85f, 0.1f), new(0.15f, 0.7f, 0.2f),
        new(0.05f, 0.7f, 0.75f), new(0.1f, 0.3f, 0.9f), new(0.55f, 0.2f, 0.85f), new(1f, 0.5f, 0.75f), new(0.02f, 0.02f, 0.02f), new(0.97f, 0.97f, 0.97f),
    };

    private readonly InkPen pen;
    private readonly InkBook book;
    private readonly InkStyle style;
    private readonly InkStampPanel stamps;

    internal InkWindow(InkPen pen, InkBook book, InkStyle style, InkStampPanel stamps) : base("Marker###GrabbySlappyMarker", ImGuiWindowFlags.AlwaysAutoResize) {
        this.pen = pen;
        this.book = book;
        this.style = style;
        this.stamps = stamps;
    }

    /// <summary>Closing it puts the marker away.</summary>
    public override void OnClose() => pen.PutAway();

    public override void OnOpen() => stamps.Opened();

    protected override void DrawBody() {
        var width = ImGui.GetFontSize() * 21f;
        PanelHeading("Tools", FontAwesomeIcon.PaintBrush, width);
        ToolGrid(width);
        ImGui.Spacing();
        PanelHeading("Colour", FontAwesomeIcon.Palette, width);
        Swatches(width);
        ImGui.Spacing();
        if(style.Tool == InkTool.Stamp) stamps.Draw(width);
        else Settings(width);
        var glows = style.Glows;
        if(UiToggle("Glow in the dark", ref glows)) style.Glow(glows);
        Tip("On: it gives off light of its own. Off: only the light around it.");
        var past = style.PastYou;
        if(UiToggle("Draw behind me", ref past)) style.Pass(past);
        Tip("Draw on what's behind you: you're faded and drawn through.");
        var moves = style.Moves;
        if(UiToggle("Move my character", ref moves)) style.Move(moves);
        Tip("Your arm and back reach to where you draw. Off: you stay as you are.");
        ImGui.Spacing();
        Drawing(width);
        ImGui.Spacing();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        ImGui.TextDisabled("Hold Shift and use the left button on yourself, or on something within reach. Esc puts the marker away.");
        ImGui.PopTextWrapPos();
    }

    // (four to a row)
    private void ToolGrid(float width) {
        var size = new Vector2((width - ImGui.GetStyle().ItemSpacing.X * 3) / 4, ImGui.GetFrameHeight() * 1.5f);
        for(var i = 0; i < Tools.Length; i++) {
            var (tool, name, tip) = Tools[i];
            var icon = InkStyle.IconOf(tool);
            if(i % 4 != 0) ImGui.SameLine();
            if(ActionTile("inktool" + i, icon, name, size, style.Tool == tool, PanelAccent, PanelSelection)) {
                pen.Drop();
                style.Use(tool);
            }
            Tip(tip);
        }
    }

    private void Swatches(float width) {
        var size = (width - ImGui.GetStyle().ItemSpacing.X * Colours.Length) / (Colours.Length + 1);
        var draw = ImGui.GetWindowDrawList();
        for(var i = 0; i < Colours.Length; i++) {
            var at = ImGui.GetCursorScreenPos();
            if(ImGui.InvisibleButton("##inkcolour" + i, new Vector2(size, size))) style.Paint(Colours[i]);
            var middle = at + new Vector2(size / 2);
            draw.AddCircleFilled(middle, size / 2 - 1, ImGui.GetColorU32(new Vector4(Colours[i], 1)), 24);
            var picked = Vector3.DistanceSquared(style.Colour, Colours[i]) < 1e-4f;
            if(picked || ImGui.IsItemHovered()) draw.AddCircle(middle, size / 2, ImGui.GetColorU32(picked ? White : White with { W = 0.4f }), 24, 2f);
            ImGui.SameLine();
        }
        var colour = style.Colour;
        ImGui.SetNextItemWidth(size);
        if(ImGui.ColorEdit3("##inkcustom", ref colour, ImGuiColorEditFlags.NoInputs)) style.Paint(colour);
        Tip("Any colour.");
    }

    private void Settings(float width) {
        var spray = style.Tool == InkTool.Spray;
        PanelHeading(style.Erasing ? "Eraser" : spray ? "Spray" : "Line", FontAwesomeIcon.SlidersH, width);
        ImGui.PushItemWidth(width - ImGui.CalcTextSize("Softness").X - ImGui.GetStyle().ItemInnerSpacing.X);
        var wide = style.Millimetres;
        if(ImGui.SliderFloat("Width", ref wide, InkStyle.Narrowest, InkStyle.Widest, "%.0f mm", ImGuiSliderFlags.Logarithmic)) style.Widen(wide);
        var softness = style.Softness * 100;
        if(!spray) {
            if(ImGui.SliderFloat("Softness", ref softness, 0f, 100f, "%.0f%%")) style.Soften(softness / 100);
            Tip("On walls and things only.");
        }
        var opacity = style.Opacity * 100;
        if(ImGui.SliderFloat("Strength", ref opacity, 5f, 100f, "%.0f%%")) style.Thin(opacity / 100);
        Tip(spray ? "How fast the paint builds up." : "On walls and things only.");
        ImGui.TextDisabled("Shift + right drag: size.");
        ImGui.PopItemWidth();
    }

    private void Drawing(float width) {
        PanelHeading("Drawing", FontAwesomeIcon.Image, width);
        var third = (width - ImGui.GetStyle().ItemSpacing.X * 2) / 3;
        ImGui.BeginDisabled(!book.CanUndo);
        if(ToolButton("Undo", FontAwesomeIcon.Undo, third, PanelAccent)) {
            pen.Drop();
            book.Undo();
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(!book.CanRedo);
        if(ToolButton("Redo", FontAwesomeIcon.Redo, third, PanelAccent)) {
            pen.Drop();
            book.Redo();
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if(ToolButton("Clear", FontAwesomeIcon.Trash, third, Coral)) {
            pen.Drop();
            book.Clear();
        }
        var half = (width - ImGui.GetStyle().ItemSpacing.X) / 2;
        ImGui.BeginDisabled(book.Walls.Latest == null);
        if(ToolButton("Save wall art", FontAwesomeIcon.Save, half, Teal, hint: "Save the wall last painted as a PNG stamp.")) stamps.Keep(InkFlatten.Wall(book.Walls.Latest!));
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(book.Skin.Empty);
        if(ToolButton("Save body art", FontAwesomeIcon.Save, half, Teal, hint: "Save what's on you, on the side last drawn on, as a PNG stamp.")) stamps.Keep(InkFlatten.Skin(book.Skin));
        ImGui.EndDisabled();
        stamps.Said(width);
        if(ToolButton("Put away", FontAwesomeIcon.Times, width, PanelAccent)) IsOpen = false;
    }
}
