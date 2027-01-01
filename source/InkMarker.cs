using System;
using Dalamud.Interface.Windowing;

namespace GrabbySlappy;

/// <summary>The marker as the rest of the plugin has it (/slappy draw): the drawings, the pen that makes them, its window, your
/// hand and their place in the picture, put together.</summary>
internal sealed class InkMarker {
    private readonly InkBook book = new();
    private readonly InkPen pen;
    private readonly InkWindow window;
    private readonly InkPicture picture;
    private readonly InkArm arm;
    private readonly InkFade fade;
    private readonly Func<nint> self;
    private readonly Func<string, PerfScope> time;

    internal InkMarker(SkinPicker picker, SkinNow skinNow, Overlay overlay, GhostPicture ghosts, HandPoser handPoser, HandFrame handFrame, PlacedHands placedHands, PropModels models, PropPack pack,
        WindowSystem windows, Func<nint> self, Func<float> uiScale, InkFade fade, Func<string, PerfScope> time) {
        this.fade = fade;
        this.time = time;
        this.self = self;
        var style = new InkStyle();
        var reach = new InkReach(self);
        pen = new InkPen(book, style, new InkSkin(book, style, picker, self), new InkScenery(overlay, ghosts.GhostHostReady, reach, self), new InkOutline(reach), uiScale, time);
        picture = new InkPicture(book, skinNow, overlay, ghosts, self);
        arm = new InkArm(book, pen, handPoser, handFrame, skinNow, models, pack, placedHands, new InkLean(), self);
        windows.AddWindow(window = new InkWindow(pen, book, style));
    }

    /// <summary>What's typed after /slappy draw.</summary>
    internal void Command(string rest) {
        switch(rest.Trim().ToLowerInvariant()) {
            case "clear": book.Clear(); return;
            case "undo": book.Undo(); return;
        }
        window.IsOpen = !window.IsOpen;
        if(window.IsOpen) pen.TakeOut(); else pen.PutAway();
    }

    /// <summary>(UI) a frame of the pen, the marker's model kept while it's out. True: the mouse is the marker's.</summary>
    internal bool Update() {
        using var timed = time("ink: pen");
        var mine = pen.Update();
        if(!pen.Out && window.IsOpen) window.IsOpen = false;   // (put away with Esc)
        arm.Hold();
        if(pen.Fades) fade.On(self());
        else fade.Off();
        return mine;
    }

    /// <summary>(The bone update, after all else that places arms) your hand to where you draw.</summary>
    internal void Pose() {
        using var timed = time("ink: arm");
        arm.Reach();
    }
    /// <summary>(The bone update, your arm where it'll be drawn) the marker into your hand.</summary>
    internal void Grip() => arm.Grip();
    /// <summary>(The bone update) the drawings as they are now.</summary>
    internal void Show() {
        using var timed = time("ink: show");
        picture.Show();
    }
}
