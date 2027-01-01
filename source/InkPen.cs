using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;

namespace GrabbySlappy;

/// <summary>Where the pen is just now: a dot of your skin, or (Skin null) a spot on a thing in the world.</summary>
internal readonly record struct InkTip(InkPoint? Skin, Vector3 At, Vector3 Normal);

/// <summary>The marker in your hand: while it's out, Shift and the left button over your own body or a thing draws on it.</summary>
internal sealed class InkPen(InkBook book, InkStyle style, InkSkin skin, InkScenery scenery, InkOutline outline, Func<float> uiScale, Func<string, PerfScope> time) {
    private const float StepPixels = 6f;       // (asked this often along the mouse's way, so a line follows the curve)
    private const int StepsMost = 8;           // (a frame, on things; on your skin one: each asking there is a pick on your body, the dear part)
    private const long HoverEvery = 60;        // (ms: the mouse moving with no stroke, how often what's under it is asked)
    private const long AskAgain = 100;         // (ms: the mouse still, how long what was under it holds)
    private const float SkinJoin = 0.05f, ThingJoin = 0.2f;   // (m: further apart than this, no line: it'd cut across)

    private bool on, stroking, onSkin, mouseWas, there;
    private bool overSkin;   // (the mouse was last on your own skin: no reach to show there)
    private bool behind;   // (a stroke's begun on a thing: till Shift's let go, you're passed through)
    private InkTip? tip;
    private long tipFresh, askedWhen;
    private Vector2 mouseLast, askedAt;
    private Vector3? last;   // (the stroke's last dot)

    internal bool Out => on;
    /// <summary>You're to be seen through: what's drawn on is behind you.</summary>
    internal bool Fades { get; private set; }
    /// <summary>Null: not drawing.</summary>
    internal InkTip? Tip => Environment.TickCount64 - tipFresh < 250 ? tip : null;
    /// <summary>The hand that draws (0 left, 1 right): your right, unless the stroke began on that arm.</summary>
    internal int Side { get; private set; } = 1;

    internal void PutAway() => on = false;
    internal void TakeOut() => on = true;

    /// <summary>A frame of it. True: the mouse is the marker's (no grab starts under it).</summary>
    internal bool Update() {
        if(on && KeyDown(VirtualKey.ESCAPE)) on = false;
        if(!on) {
            stroking = behind = Fades = false;
            scenery.Stop();
            return false;
        }
        var down = ImGui.IsMouseDown(ImGuiMouseButton.Left);
        var pressed = down && !mouseWas;
        mouseWas = down;
        if(!down) (stroking, tipFresh) = (false, 0);
        if(!stroking && ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow)) return true;   // (over a window: its own)
        // (the mouse can only be taken whole, camera and all: it's taken only while Shift says you mean to draw)
        var meant = stroking || KeyDown(VirtualKey.SHIFT);
        if(!meant) behind = false;
        if(!meant) (there, askedWhen) = (false, 0);
        var mouse = ImGui.GetMousePos();
        var now = Environment.TickCount64;
        if(meant && pressed) Press(mouse);
        else if(stroking) Stroke(mouse);
        else if(meant) Hover(mouse, now);
        // (also after the button's up: a look comes back a few frames after it's asked, the stroke's end with it)
        using(time("ink: spots"))
            while(!onSkin && scenery.Next(out var at, out var normal)) OnThing(at, normal);
        if(stroking) tipFresh = now;
        Fades = stroking ? !onSkin : meant && (behind || style.PastYou);
        if((meant || scenery.Waiting) && !(stroking && onSkin)) scenery.Look(mouse);
        var colour = there || stroking ? 0xFF000000 | style.Packed : 0xB0FFFFFF;
        var onYou = stroking ? onSkin : overSkin || scenery.OnYou && !(behind || style.PastYou);
        if(meant && !onYou && scenery.Surface is { } surface) outline.Draw(surface.At, surface.Normal, 0x90FFFFFF, 1.5f * uiScale());
        if(meant) ImGui.GetForegroundDrawList().AddCircle(mouse, 5 * uiScale(), colour, 16, 2f);
        var why = onYou && style.Erasing ? "the eraser doesn't work on skin yet"
            : (onYou ? book.Skin.Full : book.Walls.Full && !style.Erasing) ? "the drawing's full: Undo or Clear" : !there && !stroking ? Why() : null;
        if(meant && why != null) ImGui.GetForegroundDrawList().AddText(mouse + new Vector2(10, -8) * uiScale(), colour, why);
        // (the game doesn't get the click that's on something to draw on: elsewhere the camera turns as ever)
        if(there || stroking) ImGui.SetNextFrameWantCaptureMouse(true);
        return true;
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
        InkPoint point = default;
        onSkin = !(behind || style.PastYou) && skin.Pick(mouse, 0, out point);
        if(!onSkin && scenery.Under(mouse, out _, out _) == false) return;
        (stroking, there, last, tip, mouseLast) = (true, true, null, null, mouse);
        book.Begin();
        if(onSkin) {
            Side = skin.ArmOf(point) == 1 ? 0 : 1;
            OnSkin(point);
        } else {
            (Side, behind) = (1, true);
            scenery.Begin();
            scenery.Queue(mouse);
        }
    }

    // (a stroke stays on what it began on: skin, or things)
    private void Stroke(Vector2 mouse) {
        var moved = Vector2.Distance(mouseLast, mouse);
        var now = Environment.TickCount64;
        if(moved > 1f || now - askedWhen >= AskAgain) {
            var steps = onSkin ? 1 : Math.Clamp((int)MathF.Ceiling(moved / StepPixels), 1, StepsMost);
            for(var i = 1; i <= steps; i++) {
                var spot = Vector2.Lerp(mouseLast, mouse, i / (float)steps);
                if(!onSkin) scenery.Queue(spot);
                // (the drawing arm is picked straight through: it'd be in the way of its own line)
                else {
                    using var picking = time("ink: skin pick");
                    if(skin.Pick(spot, 1 << Side, out var point)) OnSkin(point);
                    else last = null;
                }
            }
            (mouseLast, askedWhen) = (mouse, now);
        }
    }

    // (a full drawing takes no more, and the eraser nothing off skin: your arm isn't to make out they do)
    private void OnSkin(in InkPoint point) {
        if(book.Skin.Full || style.Erasing) {
            tip = null;
            return;
        }
        tip = new(point, default, default);
        if(Far(point.At, SkinJoin, out var join)) book.Add(point, join);
    }

    private void OnThing(Vector3 at, Vector3 normal) {
        tip = book.Walls.Full && !style.Erasing ? null : new(null, at, normal);
        if(!Far(at, ThingJoin, out var join)) return;
        using var painting = time("ink: paint");
        book.Paint(at, normal, style, join);
    }

    /// <summary>Far enough from the last dot for another. join: near enough for a line between.</summary>
    private bool Far(Vector3 at, float joinMost, out bool join) {
        var apart = last is { } had ? Vector3.Distance(had, at) : float.MaxValue;
        join = apart <= joinMost;
        if(last != null && apart < MathF.Max(0.002f, style.Half * 0.6f)) return false;
        last = at;
        return true;
    }
}
