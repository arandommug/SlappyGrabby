using System;
using System.Collections.Generic;
using System.Numerics;
using Ape;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;

namespace GrabbySlappy;

/// <summary>The marker in your mouse (/slappy draw): held on your own body, it leaves a line on the skin.</summary>
internal sealed class InkPen(InkDrawing drawing, SkinPicker picker, Func<nint> self, Func<float> uiScale) {
    private const float StepPixels = 4f;       // (the skin's asked this often along the mouse's way, so a line follows the curve)
    private const int StepsMost = 12;          // (a frame)
    private const float PointApart = 0.002f;   // (m)
    private const float JoinMost = 0.03f;      // (m: further apart than this is another limb, not the same line)

    private readonly nint[] only = new nint[1];
    private readonly Dictionary<int, float> carried = new();   // (a spot's bones, and how much each carries it)
    private readonly List<KeyValuePair<int, float>> most = new();
    private bool on, stroking, mouseWas;
    private Vector2 mouseLast;
    private Vector3? last;   // (where the line in hand has got to)

    /// <summary>What's typed after /slappy draw.</summary>
    internal void Command(string rest) {
        switch(rest.Trim().ToLowerInvariant()) {
            case "clear": drawing.Clear(); break;
            case "undo": drawing.Undo(); break;
            default:
                on = !on;
                Chat.Print(on ? "[Slappy & Grabby] Marker out: hold the left button on your own body. /slappy draw puts it away (or Esc), /slappy draw undo, /slappy draw clear."
                    : "[Slappy & Grabby] Marker put away.");
                break;
        }
    }

    /// <summary>A frame of it. True: the mouse is the marker's (no grab starts under it).</summary>
    internal bool Update() {
        if(on && KeyDown(VirtualKey.ESCAPE)) on = false;
        if(!on) { stroking = false; return false; }
        var down = ImGui.IsMouseDown(ImGuiMouseButton.Left);
        var pressed = down && !mouseWas;
        mouseWas = down;
        if(!down) stroking = false;
        if(!stroking && ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow)) return true;   // (over a window: its own)
        var mouse = ImGui.GetMousePos();
        var there = TryHit(mouse, out _);
        ImGui.GetForegroundDrawList().AddCircle(mouse, 5 * uiScale(), there ? 0xFF5A0DF2 : 0xB0FFFFFF, 16, 2f);
        // (the game doesn't get the click that's on your skin: elsewhere the camera turns as ever)
        if(there || stroking) ImGui.SetNextFrameWantCaptureMouse(true);
        if(pressed && there) {
            stroking = true;
            drawing.Begin();
            last = null;
            mouseLast = mouse;
        }
        if(stroking) Stroke(mouseLast, mouse);
        mouseLast = mouse;
        return true;
    }

    private void Stroke(Vector2 from, Vector2 to) {
        var steps = Math.Clamp((int)MathF.Ceiling(Vector2.Distance(from, to) / StepPixels), 1, StepsMost);
        for(var i = 1; i <= steps; i++) {
            if(!TryHit(Vector2.Lerp(from, to, i / (float)steps), out var hit) || !TryPoint(hit, out var point)) {
                last = null;
                continue;
            }
            var apart = last is { } had ? Vector3.Distance(had, point.At) : float.MaxValue;
            if(last != null && apart < PointApart) continue;
            drawing.Add(point, apart <= JoinMost);
            last = point.At;
        }
    }

    /// <summary>Your own skin under a place on the screen.</summary>
    private bool TryHit(Vector2 spot, out SurfaceHit hit) {
        hit = default;
        only[0] = self();
        return only[0] != 0 && !drawing.Full && CameraPosition(out var camera) &&
               picker.MeshPick(spot, camera, only, out var actor, out _, out _, out _, out hit) && actor == only[0] && hit.Mesh != null;
    }

    /// <summary>That spot of skin as it sits at rest, carried by the eight bones that carry it most, made whole again.</summary>
    private bool TryPoint(SurfaceHit hit, out InkPoint point) {
        point = default;
        if(hit.Mesh is not { } mesh || Skin(only[0]) is not { } cloud) return false;
        var at = Vector3.Zero;
        var normal = Vector3.Zero;
        carried.Clear();
        for(var k = 0; k < 3; k++) {
            var vertex = mesh.Tri[hit.Tri * 3 + k];
            var share = k == 0 ? hit.Bary.X : k == 1 ? hit.Bary.Y : hit.Bary.Z;
            at += mesh.Rest[vertex] * share;
            normal += mesh.Normal[vertex] * share;
            for(var w = 0; w < SurfaceMesh.Slots; w++) {
                var weight = mesh.Weights[vertex * SurfaceMesh.Slots + w];
                var bone = mesh.Bones[vertex * SurfaceMesh.Slots + w];
                if(weight != 0 && bone < cloud.BoneNames.Count) carried[bone] = carried.GetValueOrDefault(bone) + weight * share;
            }
        }
        normal *= hit.Side;
        if(!(normal.LengthSquared() > 1e-10f) || carried.Count == 0) return false;
        most.Clear();
        foreach(var one in carried) most.Add(one);
        most.Sort(static (a, b) => b.Value.CompareTo(a.Value));
        var count = Math.Min(most.Count, SurfaceMesh.Slots);
        var bones = new int[count];
        var weights = new float[count];
        var total = 0f;
        for(var i = 0; i < count; i++) total += most[i].Value;
        for(var i = 0; i < count; i++) {
            bones[i] = drawing.BoneSlot(cloud.BoneNames[most[i].Key]);
            if(bones[i] < 0) return false;
            weights[i] = most[i].Value / total;
        }
        point = new(at, Vector3.Normalize(normal), bones, weights);
        return true;
    }
}
