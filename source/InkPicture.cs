using System;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>Puts your drawing on your body as it is this frame: the bones it hangs on, read as your skin's are, handed to the
/// picture.</summary>
internal sealed class InkPicture(InkDrawing drawing, SkinNow skinNow, Overlay overlay, GhostPicture ghosts, Func<nint> self) {
    // (in turn: the last one handed over may still be read by the drawing, and a new array is how it knows of a new pose)
    private readonly Matrix4x4[][] ring = { new Matrix4x4[InkSheet.BoneSlots], new Matrix4x4[InkSheet.BoneSlots], new Matrix4x4[InkSheet.BoneSlots] };
    private int turn;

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
        var bones = ring[turn = (turn + 1) % ring.Length];
        for(var b = 0; b < sheet.Bones.Length; b++) {
            var slot = cloud.BoneNames.IndexOf(sheet.Bones[b]);
            // (a bone this skin hasn't got - another top, a tail put away: what hangs on it shrinks to the feet)
            bones[b] = slot >= 0 && skinNow.SkinBoneNow(body, pose, cloud, slot, out var m) ? m * root : default;
        }
        overlay.Show(OverlayLayer.Ink, new InkFrame(sheet, bones, at, eye, now, OverlayView()));
    }
}
