using System;

namespace GrabbySlappy;

/// <summary>The marker as the rest of the plugin has it (/slappy draw): the drawing, the pen that makes it and its place in the
/// picture, put together.</summary>
internal sealed class InkMarker {
    private readonly InkPen pen;
    private readonly InkPicture picture;

    internal InkMarker(SkinPicker picker, SkinNow skinNow, Overlay overlay, GhostPicture ghosts, Func<nint> self, Func<float> uiScale) {
        var drawing = new InkDrawing();
        pen = new InkPen(drawing, picker, self, uiScale);
        picture = new InkPicture(drawing, skinNow, overlay, ghosts, self);
    }

    /// <summary>What's typed after /slappy draw.</summary>
    internal void Command(string rest) => pen.Command(rest);
    /// <summary>A frame of the pen. True: the mouse is the marker's.</summary>
    internal bool Update() => pen.Update();
    /// <summary>(The bone update) the drawing on your body as it is now.</summary>
    internal void Show() => picture.Show();
}
