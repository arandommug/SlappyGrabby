using System;

namespace GrabbySlappy;

/// <summary>The marker as the rest of the plugin has it (/slappy draw): the drawing, the pen that makes it and its place in the
/// picture, put together.</summary>
internal sealed class InkMarker {
    private readonly InkPen pen;
    private readonly InkPicture picture;
    private readonly InkArm arm;

    internal InkMarker(SkinPicker picker, SkinNow skinNow, Overlay overlay, GhostPicture ghosts,
        HandPoser handPoser, HandFrame handFrame, PropModels models, PropPack pack, Func<nint> self, Func<float> uiScale) {
        var drawing = new InkDrawing();
        pen = new InkPen(drawing, picker, self, uiScale);
        picture = new InkPicture(drawing, skinNow, overlay, ghosts, self);
        arm = new InkArm(drawing, pen, handPoser, handFrame, skinNow, models, pack, self);
    }

    /// <summary>What's typed after /slappy draw.</summary>
    internal void Command(string rest) => pen.Command(rest);
    /// <summary>(UI) a frame of the pen, the marker's model kept while it's out. True: the mouse is the marker's.</summary>
    internal bool Update() {
        var mine = pen.Update();
        arm.Hold();
        return mine;
    }
    /// <summary>(The bone update, after all else that places arms) your hand to where you draw.</summary>
    internal void Pose() => arm.Reach();
    /// <summary>(The bone update) the drawing on your body as it is now.</summary>
    internal void Show() => picture.Show();
}
