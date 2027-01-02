using System;
using System.Collections.Generic;
using System.Numerics;
using Aftertouch.Render;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;

namespace GrabbySlappy;

/// <summary>The thing under a place on the screen: where it is as it's seen (a look takes a few frames to come back), else by the
/// game's collision.</summary>
internal sealed class InkScenery(Overlay overlay, Func<long, PictureFor, bool> GhostHostReady, InkReach reach, Func<nint> self) {
    private const float Radius = 0.06f;    // (of the screen's height: how far round the mouse a look goes)
    private const long Waits = 400;        // (ms: a spot no look has covered by then is asked of the collision)
    private const long WaitsOn = 150;      // (ms: the same with the surface known: it's taken to go on flat)
    private const float Rough = 0.03f;     // (m: a spot further than this from midway between its neighbours isn't on one surface with them)
    private const float Proud = 0.05f;     // (m: in a stroke, what stands further than this off its surface is in the way of it)

    private readonly List<Vector2> waiting = new();
    private readonly List<(nint Who, Vector3 At)> others = new();   // (the people round you this frame)
    private int othersFrame = int.MinValue;
    private (Vector3 At, Vector3 Normal)? plane;   // (the last seen clearly: the stroke goes on along it where something's in the way)
    private long looked, headSince;   // (headSince: since when the oldest spot has been waiting its turn)
    private bool settled;   // (this stroke has seen its surface itself)
    private int fromLook, fromPlane, fromCollision, lost;   // (a stroke's spots by where they were found: a line in the log)

    /// <summary>Why the last spot asked about takes no ink. Null: it does, or it isn't known yet.</summary>
    internal string? Refused { get; private set; }

    /// <summary>The last spot asked about is you, as it's seen.</summary>
    internal bool OnYou { get; private set; }

    /// <summary>The surface last seen, if any.</summary>
    internal (Vector3 At, Vector3 Normal)? Surface => plane;

    /// <summary>Spots queued that aren't known yet.</summary>
    internal bool Waiting => waiting.Count > 0;
    /// <summary>How many those are.</summary>
    internal int Queued => waiting.Count;

    /// <summary>A new stroke.</summary>
    internal void Begin() {
        Say();
        settled = false;
        waiting.Clear();
    }

    /// <summary>The marker's put away: nothing more looked at.</summary>
    internal void Stop() {
        Say();
        waiting.Clear();
        plane = null;
        if(looked == 0) return;
        looked = 0;
        if(overlay.Wish is { Always: true }) overlay.Hide(OverlayLayer.Surface);
    }

    /// <summary>(Each frame it's wanted) what's round the oldest spot waiting looked at, else round the mouse.</summary>
    internal void Look(Vector2 mouse) {
        var now = Environment.TickCount64;
        var view = ImGui.GetMainViewport();
        if(view.Size.Y <= 1 || !GhostHostReady(now, PictureFor.Look) || OverlayView() is not { } through || !Root(self(), out var me, out _, out _)) return;
        var on = waiting.Count > 0 ? waiting[0] : mouse;
        overlay.Show(OverlayLayer.Surface, new SurfaceWish((on - view.Pos) / view.Size, Radius, me, now, through) { Always = true });
        looked = now;
    }

    internal void Queue(Vector2 spot) {
        if(waiting.Count == 0) headSince = Environment.TickCount64;
        if(waiting.Count < 64) waiting.Add(spot);
    }

    /// <summary>The next of the spots queued that's known now, in the order they came.</summary>
    internal bool Next(out Vector3 at, out Vector3 normal) {
        (at, normal) = (default, default);
        while(waiting.Count > 0) {
            var spot = waiting[0];
            var known = Under(spot, out at, out normal, true);
            if(known == null && Environment.TickCount64 - headSince < (settled ? WaitsOn : Waits)) return false;
            waiting.RemoveAt(0);
            headSince = Environment.TickCount64;
            if(known == true) {
                fromLook++;
                return true;
            }
            // (no look has covered it: the surface gone on with, else the collision, coarser, rather than nothing)
            if(known == null && CameraPosition(out var camera)) {
                var planed = OnPlane(spot, camera, out at, out normal);
                if((planed || Collides(spot, camera, out at, out normal)) && reach.Within(at)) {
                    if(planed) fromPlane++; else fromCollision++;
                    return true;
                }
            }
            lost++;
        }
        return false;
    }

    private void Say() {
        if(fromLook + fromPlane + fromCollision + lost > 0) Log.Information($"[ink] a stroke on a thing: {fromLook} seen, {fromPlane} on its surface, {fromCollision} by collision, {lost} left out{(lost > 0 ? $" (the last: {Refused ?? "no look in time"})" : "")}");
        fromLook = fromPlane = fromCollision = lost = 0;
    }

    /// <summary>True: a thing's there. False: nothing that can be drawn on. Null: not looked there yet.</summary>
    internal bool? Under(Vector2 spot, out Vector3 at, out Vector3 normal, bool stroke = false) {
        (at, normal) = (default, default);
        Refused = null;
        OnYou = false;
        if(!CameraPosition(out var camera)) return false;
        var now = Environment.TickCount64;
        bool? seen = overlay.Seen is { } look && now - look.At < 300 ? Seen(look.Patch, spot, camera, stroke, out at, out normal) : null;
        // (no looks to go by - the game's picture isn't drawn into: the collision, coarser)
        if(seen == null && (overlay.Seen is not { } last || now - last.At > 300)) seen = Collides(spot, camera, out at, out normal);
        if(seen == false) Refused ??= "nothing there";
        if(seen != true || reach.Within(at)) return seen;
        Refused = "too far";
        return false;
    }

    // (where in a look a place on the screen is, <paramref name="apart"/> kept from its edge. False: it doesn't cover it)
    private static bool In(DepthPatch patch, Vector2 spot, int apart, out int x, out int y) {
        var view = ImGui.GetMainViewport();
        var off = ((spot - view.Pos) / view.Size - patch.Centre) * view.Size / (Radius * view.Size.Y);
        const int side = DepthProbe.Side;
        x = Math.Clamp((int)((off.X + 1) / 2 * side), apart, side - 1 - apart);
        y = Math.Clamp((int)((off.Y + 1) / 2 * side), apart, side - 1 - apart);
        return MathF.Abs(off.X) <= 0.85f && MathF.Abs(off.Y) <= 0.85f;
    }

    /// <summary>What was just seen at a place on the screen, you as much as a thing: how far off it is says how big what's
    /// drawn there looks. Null: not looked there just now.</summary>
    internal Vector3? SeenAt(Vector2 spot) =>
        overlay.Seen is { } look && Environment.TickCount64 - look.At < 300 && In(look.Patch, spot, 0, out var x, out var y) ? look.Patch[x, y] : null;

    private bool? Seen(DepthPatch patch, Vector2 spot, Vector3 camera, bool stroke, out Vector3 at, out Vector3 normal) {
        (at, normal) = (default, default);
        const int apart = 4;
        if(!In(patch, spot, apart, out var x, out var y)) return null;
        if(patch[x, y] is not { } there) {
            Refused = "nothing seen there";
            return false;
        }
        OnYou = Root(self(), out var me, out _, out _) && Vector3.DistanceSquared(me, there) < 9 && SurfaceLook.NearBones(self(), there, .22f);
        // (you, your marker, somebody else: not a thing. A stroke goes on behind them, along what it was on - one begun
        // behind them: by the collision, which knows nothing of people)
        if(OnYou || OnSomeone(there) || stroke && settled && plane is { } on && Vector3.Dot(there - on.At, on.Normal) > Proud)
        {
            // (the surface already seen, gone on with: the collision only with none, it can lie far behind what's seen)
            if(plane != null ? OnPlane(spot, camera, out at, out normal) : Collides(spot, camera, out at, out normal)) return true;
            Refused = "something's in the way";
            return false;
        }
        if(patch[x - apart, y] is not { } a || patch[x + apart, y] is not { } b || patch[x, y - apart] is not { } c || patch[x, y + apart] is not { } d) return false;
        // (not of one piece: an edge, or you faded, which is drawn as a sieve with the wall showing through. A surface worked
        // out from that lies any which way: the last flat one is kept instead)
        if(Vector3.Distance((a + b) / 2, there) > Rough || Vector3.Distance((c + d) / 2, there) > Rough) {
            if(plane != null) {
                if(OnPlane(spot, camera, out at, out normal)) return true;
                Refused = "something's in the way";
                return false;
            }
            (at, normal) = (there, SafeNormal(camera - there, Vector3.UnitY));
            return true;
        }
        normal = SafeNormal(Vector3.Cross(b - a, d - c), SafeNormal(camera - there, Vector3.UnitY));
        if(Vector3.Dot(normal, camera - there) < 0) normal = -normal;
        // (where the mouse's own way meets the surface there: the look's dots are some pixels apart)
        at = LeanPicker.MouseRay(spot, out _, out var way) && MathF.Abs(Vector3.Dot(way, normal)) > 0.2f
            ? camera + way * (Vector3.Dot(there - camera, normal) / Vector3.Dot(way, normal)) : there;
        if(Vector3.DistanceSquared(at, there) > 0.01f) at = there;
        plane = (at, normal);
        settled |= stroke;
        return true;
    }

    private bool OnPlane(Vector2 spot, Vector3 camera, out Vector3 at, out Vector3 normal) {
        (at, normal) = (default, default);
        if(plane is not { } last || !LeanPicker.MouseRay(spot, out _, out var way)) return false;
        var into = Vector3.Dot(way, last.Normal);
        if(MathF.Abs(into) < 0.1f) return false;
        var far = Vector3.Dot(last.At - camera, last.Normal) / into;
        if(far <= 0) return false;
        (at, normal) = (camera + way * far, last.Normal);
        if(Vector3.DistanceSquared(at, last.At) >= 2.25f) return false;   // (further than you reach: another wall, maybe)
        plane = (at, normal);   // (walked along: a long way behind you is many short ones, not one too far from where it was seen)
        return true;
    }

    private bool Collides(Vector2 spot, Vector3 camera, out Vector3 at, out Vector3 normal) {
        (at, normal) = (default, default);
        if(!LeanPicker.MouseRay(spot, out _, out var way) || !BGCollisionModule.RaycastMaterialFilter(camera, way, out var hit, 30f)) return false;
        (at, normal) = (hit.Point, PropGhost.RpNormal(hit, way));
        return true;
    }

    // (somebody else: who's round you is gathered once a frame, not for every spot of a stroke)
    private bool OnSomeone(Vector3 spot) {
        if(othersFrame != renderFrame) Gather();
        foreach(var (who, at) in others)
            if(Vector3.DistanceSquared(at, spot) <= 9 && SurfaceLook.NearBones(who, spot, .08f)) return true;
        return false;
    }

    private void Gather() {
        othersFrame = renderFrame;
        others.Clear();
        var me = self();
        if(!Root(me, out var stand, out _, out _)) return;
        foreach(var who in Objects)
            if(who.ObjectKind is ObjectKind.Pc or ObjectKind.BattleNpc or ObjectKind.EventNpc or ObjectKind.Companion or ObjectKind.Mount &&
               who.Address != me && Vector3.DistanceSquared(who.Position, stand) < 25) others.Add((who.Address, who.Position));
    }
}
