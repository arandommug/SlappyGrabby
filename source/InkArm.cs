using System;
using System.Collections.Generic;
using System.Numerics;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;
using SlappyProps;

namespace GrabbySlappy;

/// <summary>Your arm while you draw on yourself within its reach: the hand is asked to where it'd hold a marker with its tip on
/// the spot, and a lipstick is put in it as that marker.</summary>
internal sealed class InkArm(InkDrawing drawing, InkPen pen, HandPoser handPoser, HandFrame handFrame, SkinNow skinNow, PropModels models, PropPack pack, Func<nint> self) {
    private const string Marker = "rp_lipstick";
    private const float TipAt = 0.088f, HeldAt = 0.030f;   // (m along it, from its foot: as its catalog entry has its tip and grip)

    private readonly Arms.PutArm put = new();
    private readonly RpItem kept = new() { P = null! };
    private readonly Part[] parts = new Part[16];
    private InkPoint? aim;
    private int side = 1;
    private float weight;
    private string? look;

    /// <summary>(UI, every frame) the marker's model is wanted while the pen is out.</summary>
    internal void Hold() {
        var who = self();
        if(who == 0 || !pen.Out && weight <= 0) return;
        if(!pack.Here(Marker)) {
            pack.Want(Marker, PropFetch.For.You);
            return;
        }
        models.Want(who, PropSlots.RpInkSlot, look ??= LookKey(Marker, LeashSkinClassic, null));
    }

    /// <summary>(The bone update, after all else that places arms.)</summary>
    internal unsafe void Reach() {
        var who = self();
        var tip = pen.Tip;
        if(who == 0 || !pen.Out) {
            weight = 0;
            aim = null;
            if(who != 0) Hide(who);
            return;
        }
        if(tip != null) {
            if(pen.Side != side) weight = 0;
            (aim, side) = (tip, pen.Side);
        }
        var pose = Pose(who, out _);
        if(aim is not { } point || pose == null || Skin(who) is not { } cloud) {
            Hide(who);
            return;
        }
        var body = BodyFor(who);
        if(!Posed(body, pose, cloud, point, out var at, out var normal)) return;
        var upper = BoneIndex(body, pose, side == 0 ? "j_ude_a_l" : "j_ude_a_r");
        var fore = BoneIndex(body, pose, side == 0 ? "j_ude_b_l" : "j_ude_b_r");
        var hand = BoneIndex(body, pose, side == 0 ? "j_te_l" : "j_te_r");
        if(upper < 0 || fore < 0 || hand < 0 || !Read(pose, upper, out var shoulder, out _) || !Read(pose, fore, out var elbow, out _) || !Read(pose, hand, out var wrist, out _) ||
           !handPoser.PalmNormal(body, pose, side, out var palmNow, out var fingersNow, out _)) return;

        // the marker leans off the skin toward the shoulder, the fingers toward its tip, the palm to the skin
        var toShoulder = shoulder - at;
        var back = SafeNormal(normal * 0.8f + SafeNormal(toShoulder - normal * Vector3.Dot(toShoulder, normal), Vector3.UnitY) * 0.6f, normal);
        var grip = at + back * (TipAt - HeldAt);
        var fingers = SafeNormal(SafeNormal(grip - shoulder, -back) - back, -back);
        var palm = SafeNormal(fingers * Vector3.Dot(normal, fingers) - normal, -Vector3.UnitY);
        var length = fingersNow.Length();
        var goal = grip - fingers * (length * 1.2f) - palm * 0.02f;
        var reaches = Vector3.Distance(shoulder, goal) <= (Vector3.Distance(shoulder, elbow) + Vector3.Distance(elbow, wrist)) * 0.98f;
        weight = Math.Clamp(weight + lastDt * (tip != null && reaches ? 4f : -3f), 0, 1);
        if(weight <= 0) {
            Hide(who);
            return;
        }
        var share = SmoothStep(weight);

        using var lent1 = Spare.Set(out HashSet<int> touched);
        using var lent2 = Spare.Map(out Dictionary<int, hkQsTransformf> starts);
        foreach(var index in Subtree(body, pose, upper)) {
            var bone = BoneAt(pose, index, hkaPose.PropagateOrNot.DontPropagate);
            if(bone == null) continue;
            var start = handFrame.StartAfterHands(body, who, index, *bone);
            *bone = start;
            starts[index] = start;
        }
        var outward = side == 0 ? 1f : -1f;   // (model +X: the character's left)
        handPoser.PlaceArm(body, pose, side, Vector3.Lerp(wrist, goal, share), SafeNormal(Vector3.Lerp(SafeNormal(fingersNow, fingers), fingers, share), fingers),
            SafeNormal(Vector3.Lerp(palmNow, palm, share), palm), new Vector3(outward * 0.6f, -1f, -0.2f), 0, put, touched);
        handPoser.GripFingersPose(body, pose, side, touched, 0.6f);
        foreach(var (index, start) in starts) {
            var bone = BoneAt(pose, index, hkaPose.PropagateOrNot.DontPropagate);
            if(bone != null) handFrame.RememberAfterHands(body, who, index, start, *bone, touched.Contains(index));
        }
        // (the marker from where the hand got to, not where it was asked: it stays in the fingers)
        if(share < 0.5f || !Read(pose, hand, out var got, out _)) Hide(who);
        else Put(who, got + fingers * (length * 1.2f) + palm * 0.02f, -back);
    }

    /// <summary>A spot of the body at rest, where it is now (as the model is drawn).</summary>
    private bool Posed(Body body, PoseView pose, SkinCloud cloud, InkPoint point, out Vector3 at, out Vector3 normal) {
        at = normal = default;
        var all = 0f;
        for(var k = 0; k < point.Bones.Length; k++) {
            var slot = cloud.BoneNames.IndexOf(drawing.Bone(point.Bones[k]));
            if(slot < 0 || !skinNow.SkinBoneNow(body, pose, cloud, slot, out var m)) continue;
            at += Vector3.Transform(point.At, m) * point.Weights[k];
            normal += Vector3.TransformNormal(point.Normal, m) * point.Weights[k];
            all += point.Weights[k];
        }
        if(all <= 0) return false;
        at /= all;
        normal = SafeNormal(normal, Vector3.UnitZ);
        return true;
    }

    private unsafe void Put(nint who, Vector3 heldAt, Vector3 along) {
        var by = models.By(who, PropSlots.RpInkSlot);
        if(!by.There || pack.Rigs is not { } rigs || !rigs.TryGetValue(Marker, out var rig) || !Root(who, out var at, out var turn, out var scale) ||
           !rig.Sample(parts, 0, 1, 1, 1)) return;
        parts[3] = Part.Identity with { Scale = new Vector3(0.001f) };   // (its cap: off and put away)
        var origin = at + Vector3.Transform((heldAt - along * HeldAt) * scale, turn);
        PropBones.Put(kept, by, rig, parts, origin, Quaternion.Normalize(turn * FromTo(Vector3.UnitZ, along)), scale.Y);
    }

    private void Hide(nint who) {
        var by = models.By(who, PropSlots.RpInkSlot);
        if(by.There) by.Show(false);
    }
}
