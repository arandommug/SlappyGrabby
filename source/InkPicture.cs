using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>Puts your drawing on your body as it is this frame: the bones it hangs on, read as your skin's are, handed to the
/// picture.</summary>
internal sealed class InkPicture(InkDrawing drawing, SkinNow skinNow, Overlay overlay, GhostPicture ghosts, Func<nint> self) {
    // (in turn: the last one handed over may still be read by the drawing)
    private readonly Matrix4x4[][] ring = { new Matrix4x4[InkSheet.BoneSlots], new Matrix4x4[InkSheet.BoneSlots], new Matrix4x4[InkSheet.BoneSlots] };
    private readonly Matrix4x4[] last = new Matrix4x4[InkSheet.BoneSlots];   // (each bone as last found)
    private readonly int[] slots = new int[InkSheet.BoneSlots];             // (where in your skin's list each of the drawing's is)
    private string[]? slotsFor;
    private List<string>? slotsIn;
    private int generation, turn;

    /// <summary>(The bone update.)</summary>
    internal unsafe void Show() {
        if(!Client.IsLoggedIn) drawing.Clear();   // (the next character starts clean)
        if(drawing.Sheet() is not { } sheet) {
            overlay.Hide(OverlayLayer.Ink);
            return;
        }
        var now = Environment.TickCount64;
        var who = self();
        if(who == 0 || !ghosts.GhostHostReady(now, PictureFor.Effect)) return;
        RequestSkin(who);
        if(Skin(who) is not { } cloud || !Root(who, out var at, out var rootTurn, out var scale) || !CameraPosition(out var eye)) return;
        var pose = Pose(who, out _);
        if(pose == null) return;
        var body = BodyFor(who);
        var root = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rootTurn);
        Find(sheet, cloud.BoneNames);
        var bones = ring[turn = (turn + 1) % ring.Length];
        for(var b = 0; b < sheet.Bones.Length; b++) {
            // (a bone that isn't there for a moment, or with another top on: as it last was, rather than flung off)
            if(slots[b] >= 0 && skinNow.SkinBoneNow(body, pose, cloud, slots[b], out var m)) last[b] = m;
            bones[b] = last[b] * root;
        }
        overlay.Show(OverlayLayer.Ink, new InkFrame(sheet, bones, at, eye, now, OverlayView()));
    }

    // (looked up when the drawing or your skin's another, not every frame)
    private void Find(InkSheet sheet, List<string> names) {
        if(generation != sheet.Generation) {
            Array.Clear(last);
            generation = sheet.Generation;
        }
        if(ReferenceEquals(slotsFor, sheet.Bones) && ReferenceEquals(slotsIn, names)) return;
        for(var b = 0; b < sheet.Bones.Length; b++) slots[b] = names.IndexOf(sheet.Bones[b]);
        slotsFor = sheet.Bones;
        slotsIn = names;
    }
}
