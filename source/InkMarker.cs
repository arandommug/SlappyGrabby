using System;
using Dalamud.Interface.Windowing;

namespace GrabbySlappy;

/// <summary>The marker as the rest of the plugin has it (/slappy draw, and its button): the drawings, the pen that makes them,
/// its window, your hand and their place in the picture, put together.</summary>
internal sealed class InkMarker {
    private readonly InkBook book = new();
    private readonly InkPen pen;
    private readonly InkWindow window;
    private readonly InkPicture picture;
    private readonly InkArm arm;
    private const float SeenPast = 0.35f;   // (how solid you're drawn while a stroke is behind you)
    private readonly ModelFade fade;
    private readonly Func<nint> self;
    private readonly Func<string, PerfScope> time;

    internal InkMarker(SkinPicker picker, SkinNow skinNow, Overlay overlay, GhostPicture ghosts, HandPoser handPoser, HandFrame handFrame, PlacedHands placedHands, PropModels models, PropPack pack,
        WindowSystem windows, LetGoOfAll letGo, MouseOwner mouseOwner, Func<nint> self, Func<float> uiScale, ModelFade fade, Func<string, PerfScope> time) {
        this.fade = fade;
        this.time = time;
        this.self = self;
        var style = new InkStyle();
        var reach = new InkReach(self);
        var shelf = new InkStampShelf();
        var skin = new InkSkin(book, style, picker, self);
        var scenery = new InkScenery(overlay, ghosts.GhostHostReady, reach, self);
        pen = new InkPen(book, style, skin, scenery, new InkOutline(reach), new InkNib(book, style, new InkMist(book, style, skin)), new InkStamper(book, style, shelf, skin), new InkAdjust(style, mouseOwner, uiScale, PointerPin.Hold), new InkTrace(),
            new InkPreview(style, shelf, self, uiScale), uiScale, time);
        picture = new InkPicture(book, skinNow, overlay, ghosts, self);
        arm = new InkArm(book, pen, style, handPoser, handFrame, skinNow, models, pack, placedHands, new InkLean(), self);
        windows.AddWindow(window = new InkWindow(pen, book, style, new InkStampPanel(style, shelf)));
        letGo.Add("the marker", () => window.IsOpen = false);   // (STOP ALL)
    }

    /// <summary>The marker's window: the marker's out while it's open.</summary>
    internal Window Window => window;

    /// <summary>What's typed after /slappy draw.</summary>
    internal void Command(string rest) {
        switch(rest.Trim().ToLowerInvariant()) {
            case "clear": pen.Drop(); book.Clear(); return;
            case "undo": pen.Drop(); book.Undo(); return;
            case "redo": pen.Drop(); book.Redo(); return;
        }
        window.Toggle();
    }

    /// <summary>(UI) a frame of the pen, the marker's model kept while it's out. True: the mouse is the marker's.</summary>
    internal bool Update() {
        using var timed = time("ink: pen");
        // (the marker's out just while its window's open, however that was done: the command, its button, STOP ALL, its cross)
        if(window.IsOpen) pen.TakeOut();
        else pen.PutAway();
        var mine = pen.Update();
        if(!pen.Out) window.IsOpen = false;   // (put away with Esc)
        arm.Hold();
        if(pen.Fades) fade.To(self(), SeenPast);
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
        picture.Show(pen.Out);
    }
}
