using Dalamud.Bindings.ImGui;

namespace GrabbySlappy;

/// <summary>The marker's little window: up while it's out, with its colour, its width, undo and clear.</summary>
internal sealed class InkWindow : ZoomWindow {
    private readonly InkPen pen;
    private readonly InkBook book;
    private readonly InkStyle style;

    internal InkWindow(InkPen pen, InkBook book, InkStyle style) : base("Marker###GrabbySlappyMarker", ImGuiWindowFlags.AlwaysAutoResize) {
        this.pen = pen;
        this.book = book;
        this.style = style;
    }

    /// <summary>Closing it puts the marker away.</summary>
    public override void OnClose() => pen.PutAway();

    protected override void DrawBody() {
        if(ImGui.RadioButton("Brush", !style.Erasing)) style.Rub(false);
        ImGui.SameLine();
        if(ImGui.RadioButton("Eraser", style.Erasing)) style.Rub(true);
        var colour = style.Colour;
        if(ImGui.ColorEdit3("Colour", ref colour, ImGuiColorEditFlags.NoInputs)) style.Paint(colour);
        var width = style.Millimetres;
        if(ImGui.SliderFloat("Width", ref width, 2f, 100f, "%.0f mm", ImGuiSliderFlags.Logarithmic)) style.Widen(width);
        var softness = style.Softness * 100;
        if(ImGui.SliderFloat("Softness", ref softness, 0f, 100f, "%.0f%%")) style.Soften(softness / 100);
        var opacity = style.Opacity * 100;
        if(ImGui.SliderFloat("Strength", ref opacity, 5f, 100f, "%.0f%%")) style.Thin(opacity / 100);
        var past = style.PastYou;
        if(ImGui.Checkbox("Draw behind me", ref past)) style.Pass(past);
        if(ImGui.Button("Undo")) book.Undo();
        ImGui.SameLine();
        if(ImGui.Button("Clear")) book.Clear();
        ImGui.SameLine();
        if(ImGui.Button("Put away")) IsOpen = false;
        ImGui.TextDisabled("Shift + left drag on yourself, or a thing within reach.");
        ImGui.TextDisabled("Softness, strength and the eraser: on things, not yet on skin.");
    }
}
