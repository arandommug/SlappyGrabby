using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;

namespace GrabbySlappy;

/// <summary>Where the pen is just now: a dot of your skin, or (Skin null) a spot on a thing in the world.</summary>
internal readonly record struct InkTip(InkPoint? Skin, Vector3 At, Vector3 Normal);

/// <summary>The marker in your hand: while it's out, Shift and the left button over your own body or a thing uses the tool on it.</summary>
internal sealed class InkPen(InkBook book, InkStyle style, InkSkin skin, InkScenery scenery, InkOutline outline,
    InkNib nib, InkStamper stamper, InkAdjust adjust, InkTrace trace, InkPreview preview, Func<float> uiScale, Func<string, PerfScope> time) {
    private const float StepPixels = 6f;       // (asked this often along the mouse's way, so a line follows the curve)
    private const int StepsMost = 8;           // (a frame, on things; on your skin one: each asking there is a pick on your body, the dear part)
    private const int ShapeQueued = 24;        // (spots of a shape waiting to be looked at on a thing)
    private const int ShapePicks = 2;          // (of a shape on your skin, a frame)
    private const long HoverEvery = 60;        // (ms: the mouse moving with no stroke, how often what's under it is asked)
    private const long AskAgain = 100;         // (ms: the mouse still, how long what was under it holds)

    private bool on, stroking, onSkin, mouseWas, there;
    private bool overSkin;   // (the mouse was last on your own skin: no reach to show there)
    private bool behind;   // (a stroke's begun on a thing: till Shift's let go, you're passed through)
    private long tipFresh, askedWhen;
    private Vector2 mouseLast, askedAt, pressedAt;

    internal bool Out => on;
    /// <summary>You're to be seen through: what's drawn on is behind you.</summary>
    internal bool Fades { get; private set; }
    /// <summary>Null: not drawing.</summary>
    internal InkTip? Tip => Environment.TickCount64 - tipFresh < 250 ? nib.Tip : null;
    /// <summary>The hand that draws (0 left, 1 right): your right, unless the stroke began on that arm.</summary>
    internal int Side { get; private set; } = 1;
    // (the drawing arm is picked straight through: it'd be in the way of its own line. One that stays put isn't)
    private int Through => style.Moves ? 1 << Side : 0;

    internal void PutAway() => on = false;
    internal void TakeOut() => on = true;

    /// <summary>What's still on its way is left off: something's being taken back.</summary>
    internal void Drop() {
        trace.Stop();
        scenery.Begin();
    }

    /// <summary>A frame of it. True: the mouse is the marker's (no grab starts under it).</summary>
    internal bool Update() {
        if(on && KeyDown(VirtualKey.ESCAPE)) on = false;
        if(!on) {
            stroking = behind = Fades = false;
            adjust.Stop();
            trace.Stop();
            scenery.Stop();
            return false;
        }
        var down = ImGui.IsMouseDown(ImGuiMouseButton.Left);
        var pressed = down && !mouseWas;
        mouseWas = down;
        var mouse = ImGui.GetMousePos();
        if(!down) {
            trace.Release(style.Tool, mouse);
            (stroking, tipFresh) = (false, 0);
        }
        Follow();
        var overWindow = !stroking && adjust.At == null && ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow);
        if(overWindow && !trace.Going) return true;   // (over a window: its own)
        var shift = !overWindow && KeyDown(VirtualKey.SHIFT);
        if(!stroking) adjust.Update(mouse, ImGui.IsMouseDown(ImGuiMouseButton.Right), shift);
        else adjust.Stop();
        var adjusting = adjust.At != null;   // (the tool being sized or turned: nothing's drawn meanwhile)
        // (the mouse can only be taken whole, camera and all: it's taken only while Shift says you mean to draw)
        var meant = stroking || adjusting || shift;
        if(!meant && !trace.Going) behind = false;
        if(!meant) (there, askedWhen) = (false, 0);
        var now = Environment.TickCount64;
        if(meant && pressed && !adjusting) Press(mouse);
        else if(stroking) Held(mouse);
        else if(meant && !adjusting) Hover(mouse, now);
        // (also after the button's up: a look comes back a few frames after it's asked, the stroke's end with it)
        using(time("ink: spots"))
            while(!onSkin && scenery.Next(out var at, out var normal)) Landed(at, normal);
        if(stroking || trace.Going || !onSkin && scenery.Waiting) tipFresh = now;
        Fades = stroking || trace.Going ? !onSkin : meant && (behind || style.PastYou);
        var shown = adjust.At ?? mouse;
        if(adjusting) ImGui.SetMouseCursor(ImGuiMouseCursor.None);   // (held in place: not seen tugging at it)
        if((meant || scenery.Waiting) && !(stroking && onSkin)) scenery.Look(shown);
        if(meant) Show(shown);
        // (with Shift held the mouse is all the marker's, its right button for sizing: let go of Shift to turn the camera)
        if(meant) ImGui.SetNextFrameWantCaptureMouse(true);
        return true;
    }

    // (what you'd draw on and with, and why you can't, by the mouse)
    private void Show(Vector2 mouse) {
        var colour = there || stroking ? 0xFF000000 | style.Packed : 0xB0FFFFFF;
        var onYou = stroking ? onSkin : overSkin || scenery.OnYou && !(behind || style.PastYou);
        if(!onYou && scenery.Surface is { } surface) outline.Draw(surface.At, surface.Normal, 0x90FFFFFF, 1.5f * uiScale());
        var near = !onYou ? scenery.Surface?.At : stroking ? null : scenery.SeenAt(mouse);
        var ring = preview.Cursor(mouse, near, style.Erasing && (there || stroking) ? 0xFFFFFFFF : colour);
        if(trace.From is { } from) preview.Shape(from, mouse);
        var adjusting = adjust.At != null;
        if(style.Tool == InkTool.Stamp && (there || adjusting) && !stroking) preview.Stamp(mouse);
        var full = !style.Erasing && (onYou ? book.Skin.Full : book.Walls.Full);
        var why = adjusting ? adjust.Says : full ? "the drawing's full: Undo or Clear" : !there && !stroking ? Why() : style.Tool == InkTool.Stamp ? stamper.Waiting : null;
        if(why != null) ImGui.GetForegroundDrawList().AddText(mouse + new Vector2(ring + 6 * uiScale(), -8 * uiScale()), colour, why);
    }

    // (over yourself, not passing through: it's your skin that was wanted, and how far what's behind is says nothing)
    private string? Why() =>
        scenery.OnYou && !(behind || style.PastYou) ? "no bare skin found here" : scenery.Refused;

    // (the pick's the dear part: not asked anew every frame of a mouse that's lying still)
    private void Hover(Vector2 mouse, long now) {
        if(now - askedWhen < (Vector2.DistanceSquared(mouse, askedAt) <= 1f ? AskAgain : HoverEvery)) return;
        (askedAt, askedWhen) = (mouse, now);
        using(time("ink: skin pick")) overSkin = !(behind || style.PastYou) && skin.Pick(mouse, 0, out _);
        there = overSkin || scenery.Under(mouse, out _, out _) == true;
    }

    private void Press(Vector2 mouse) {
        trace.Stop();
        InkPoint point = default;
        onSkin = !(behind || style.PastYou) && skin.Pick(mouse, 0, out point);
        if(!onSkin && scenery.Under(mouse, out _, out _) == false) return;
        (stroking, there, mouseLast, pressedAt) = (true, true, mouse, mouse);
        nib.Begin();
        book.Begin();
        scenery.Begin();
        if(onSkin) Side = skin.ArmOf(point) == 1 ? 0 : 1;
        else (Side, behind) = (1, true);
        if(style.Shaping) trace.Drag(mouse);
        else if(!onSkin) scenery.Queue(mouse);
        else if(style.Tool == InkTool.Stamp) stamper.OnSkin(mouse);
        else if(style.Tool == InkTool.Spray) nib.Mist(mouse, Through);
        else nib.Skin(point);
    }

    // (a stroke stays on what it began on: skin, or things)
    private void Held(Vector2 mouse) {
        if(style.Shaping || style.Tool == InkTool.Stamp) return;
        if(style.Tool == InkTool.Spray) {
            Spray(mouse);
            return;
        }
        var moved = Vector2.Distance(mouseLast, mouse);
        var now = Environment.TickCount64;
        if(moved <= 1f && now - askedWhen < AskAgain) return;
        var steps = onSkin ? 1 : Math.Clamp((int)MathF.Ceiling(moved / StepPixels), 1, StepsMost);
        for(var i = 1; i <= steps; i++) {
            var spot = Vector2.Lerp(mouseLast, mouse, i / (float)steps);
            if(onSkin) Dot(spot);
            else scenery.Queue(spot);
        }
        (mouseLast, askedWhen) = (mouse, now);
    }

    // (a spray goes on while it's held still)
    private void Spray(Vector2 mouse) {
        if(onSkin) {
            using var picking = time("ink: skin pick");
            nib.Mist(mouse, Through);
        } else if(!scenery.Waiting) scenery.Queue(mouse);
    }

    private void Dot(Vector2 spot) {
        using var picking = time("ink: skin pick");
        if(skin.Pick(spot, Through, out var point)) nib.Skin(point);
        else nib.Lift();
    }

    // (a shape let go of is drawn a little each frame, the hand going its way)
    private void Follow() {
        if(onSkin)
            for(var i = 0; i < ShapePicks && trace.Next(out var spot); i++) Dot(spot);
        else
            while(scenery.Queued < ShapeQueued && trace.Next(out var spot)) scenery.Queue(spot);
    }

    private void Landed(Vector3 at, Vector3 normal) {
        using var painting = time("ink: paint");
        if(style.Tool == InkTool.Stamp) stamper.OnThing(at, normal, pressedAt);
        else nib.Thing(at, normal);
    }
}
