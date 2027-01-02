using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>Puts your drawings in the picture as they are this frame: the one on your body hung on its bones, read as your
/// skin's are, and the paint on things where it lies.</summary>
internal sealed class InkPicture(InkBook book, SkinNow skinNow, Overlay overlay, GhostPicture ghosts, Func<nint> self) {
    // (in turn: the last one handed over may still be read by the drawing)
    private readonly Matrix4x4[][] ring = { new Matrix4x4[InkSheet.BoneSlots], new Matrix4x4[InkSheet.BoneSlots], new Matrix4x4[InkSheet.BoneSlots] };
    private readonly Matrix4x4[] last = new Matrix4x4[InkSheet.BoneSlots];   // (each bone as last found)
    private readonly int[] slots = new int[InkSheet.BoneSlots];             // (where in your skin's list each of the drawing's is)
    private string[]? slotsFor;
    private List<string>? slotsIn;
    private int generation, turn;
    private uint place;

    /// <summary>(The bone update, after all that poses you.)</summary>
    /// <param name="inHand">The marker's out: your body is wanted as it's drawn from before the first dot.</param>
    internal void Show(bool inHand) {
        if(!Client.IsLoggedIn) book.Clear();   // (the next character starts clean)
        if(Client.TerritoryType != place) {
            book.ClearThings();
            place = Client.TerritoryType;
        }
        var walls = book.Walls.Plates();
        var skin = book.Skin.Sheet();
        if(inHand || skin != null) Measure();
        var now = Environment.TickCount64;
        if(walls.Length == 0 && skin == null || !ghosts.GhostHostReady(now, PictureFor.Effect) || !CameraPosition(out var eye)) {
            overlay.Hide(OverlayLayer.Ink);
            return;
        }
        InkPage? worn = skin == null ? null : Worn(skin);
        overlay.Show(OverlayLayer.Ink, new InkFrame(worn, walls, eye, now, OverlayView()));
    }

    // (what Customize+ and others make of your body after it's posed is measured by itself only out of GPose and for whoever has a
    // hand on them: unasked, the paint, and the pick that lays it, would lie under whatever they grow on you)
    private void Measure() {
        var who = self();
        if(who == 0 || Follows(who)) return;
        RecordPre(who);
        Follow(who);
    }

    private unsafe InkPage? Worn(InkSheet sheet) {
        var who = self();
        if(who == 0) return null;
        RequestSkin(who);
        if(Skin(who) is not { } cloud || !Root(who, out var at, out var rootTurn, out var scale)) return null;
        var pose = Pose(who, out _);
        if(pose == null) return null;
        var body = BodyFor(who);
        var root = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rootTurn);
        Find(sheet, cloud.BoneNames);
        var bones = ring[turn = (turn + 1) % ring.Length];
        for(var b = 0; b < sheet.Bones.Length; b++) {
            // (a bone that isn't there for a moment, or with another top on: as it last was, rather than flung off)
            if(slots[b] >= 0 && skinNow.SkinBoneNow(body, pose, cloud, slots[b], out var m)) last[b] = m;
            bones[b] = last[b] * root;
        }
        return new InkPage(sheet, bones, at);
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
