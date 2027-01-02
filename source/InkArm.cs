using System;
using System.Collections.Generic;
using System.Numerics;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;
using SlappyProps;

namespace GrabbySlappy;

/// <summary>Your arm while you draw: the hand is asked to where it'd hold a marker with its tip on the spot, elbow, shoulder
/// and back going as APE's arm guide has them, and a lipstick is put in it as that marker.</summary>
internal sealed class InkArm(InkBook book, InkPen pen, InkStyle style, HandPoser handPoser, HandFrame handFrame, SkinNow skinNow, PropModels models, PropPack pack, PlacedHands placedHands, InkLean lean, Func<nint> self) {
    private const string Marker = "rp_lipstick";
    private const float TipAt = 0.088f, HeldAt = 0.030f;   // (m along it, from its foot: as its catalog entry has its tip and grip)

    private readonly Arms.PutArm put = new();
    private readonly RpItem kept = new() { P = null! };
    private readonly Part[] parts = new Part[16];
    private InkTip? aim;
    private int side = 1;
    private float weight;
    private readonly PlacedHand guided = new();
    private Vector3 shown;   // (the spot as the hand's got to it, model space: eased from one to the next)
    private (int Side, Vector3 At, Vector3 Normal)? holding;   // (the marker's to be put in that hand this frame)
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

    /// <summary>(The bone update, with the other posed hands.)</summary>
    internal unsafe void Reach() {
        var who = self();
        var tip = style.Moves ? pen.Tip : null;   // (switched off in a stroke: the arm goes back down as after one)
        holding = null;
        if(who == 0 || !pen.Out && weight <= 0) {
            Rest();
            if(who != 0) Hide(who);
            return;
        }
        if(tip is { } drawn) {
            // (on your skin the pen says which hand; on a thing, the one on that side as the arm goes up)
            if(drawn.Skin != null && pen.Side != side) weight = 0;
            if(drawn.Skin != null) side = pen.Side;
            else if(weight <= 0) side = OnLeft(who, drawn.At) ? 0 : 1;
            aim = tip;
        }
        var pose = Pose(who, out _);
        if(aim is not { } point || pose == null || Skin(who) is not { } cloud) {
            Hide(who);
            return;
        }
        var body = BodyFor(who);
        if(!Posed(who, body, pose, cloud, point, out var at, out var normal)) return;
        var upper = BoneIndex(body, pose, side == 0 ? "j_ude_a_l" : "j_ude_a_r");
        var fore = BoneIndex(body, pose, side == 0 ? "j_ude_b_l" : "j_ude_b_r");
        var hand = BoneIndex(body, pose, side == 0 ? "j_te_l" : "j_te_r");
        if(upper < 0 || fore < 0 || hand < 0 || !Read(pose, upper, out var shoulder, out _) || !Read(pose, fore, out var elbow, out _) || !Read(pose, hand, out var wrist, out _)) return;
        var length = Vector3.Distance(shoulder, elbow) + Vector3.Distance(elbow, wrist);
        // (your own skin: the hand goes only where the arm does - the ink goes anywhere)
        var goes = tip != null && (point.Skin == null || Vector3.Distance(shoulder, at) <= length + 0.1f);
        shown = weight <= 0 ? at : Vector3.Lerp(shown, at, 1 - MathF.Exp(-lastDt * 16f));
        weight = Math.Clamp(weight + lastDt * (goes ? 2.5f : -2.5f), 0, 1);
        if(weight <= 0) {
            Rest();
            Hide(who);
            return;
        }
        Place(who, body, pose, shown, normal, point.Skin == null, SmoothStep(weight));
        holding = (side, shown, normal);
    }

    private unsafe void Place(nint who, Body body, PoseView pose, Vector3 at, Vector3 normal, bool onThing, float share) {
        var upper = BoneIndex(body, pose, side == 0 ? "j_ude_a_l" : "j_ude_a_r");
        var fore = BoneIndex(body, pose, side == 0 ? "j_ude_b_l" : "j_ude_b_r");
        var hand = BoneIndex(body, pose, side == 0 ? "j_te_l" : "j_te_r");
        using var lent1 = Spare.Set(out HashSet<int> touched);
        using var lent2 = Spare.Map(out Dictionary<int, hkQsTransformf> starts);
        using var lent3 = Spare.Map(out Dictionary<int, hkQsTransformf> turned);
        handPoser.StartUpperBody(who, body, pose, starts);
        if(!Read(pose, upper, out var shoulder, out _) || !Read(pose, fore, out var elbow, out _) || !Read(pose, hand, out var wrist, out _) ||
           !handPoser.PalmNormal(body, pose, side, out _, out var fingersNow, out _)) return;
        var length = Vector3.Distance(shoulder, elbow) + Vector3.Distance(elbow, wrist);

        // the marker leans off the surface toward the shoulder, the fingers toward its tip, the palm to the surface
        var toShoulder = shoulder - at;
        var back = SafeNormal(normal * 0.8f + SafeNormal(toShoulder - normal * Vector3.Dot(toShoulder, normal), Vector3.UnitY) * 0.6f, normal);
        var grip = at + back * (TipAt - HeldAt);
        var fingers = SafeNormal(SafeNormal(grip - shoulder, -back) - back, -back);
        var palm = SafeNormal(fingers * Vector3.Dot(normal, fingers) - normal, -Vector3.UnitY);
        var goal = grip - fingers * (fingersNow.Length() * 1.2f) - palm * 0.02f;

        var chest = BoneIndex(body, pose, "j_sebo_c");
        var heading = Read(pose, chest, out _, out var chestTurn) ? Quaternion.Normalize(chestTurn * Quaternion.Inverse(RestTurn(pose, chest))) : Quaternion.Identity;
        var outward = side == 0 ? 1f : -1f;   // (model +X: the character's left)
        // (how a person holds a hand there: from APE's table of real arms)
        var guide = placedHands.PlaceHand(guided, body, shoulder, goal, fingers, palm, heading, length, outward, true);
        var trunk = guide?.Body ?? Vector3.Zero;   // (twist, lean, side)
        trunk.Y = lean.Step(body, pose, heading, shoulder, goal, length, trunk.Y, onThing, lastDt);
        var turn = handPoser.TurnUpperBody(who, body, pose, heading, trunk * share, outward, starts, touched);
        var top = handPoser.ArmTop(body, pose, side, upper);
        if(guide is { } lifts && top != upper && Read(pose, top, out var collar, out _)) {
            var frame = Quaternion.Normalize(turn * heading);
            RotateSubtree(body, pose, top, collar, frame * Quaternion.Slerp(Quaternion.Identity, lifts.Collar, share) * Quaternion.Inverse(frame), touched);
        }
        // (the arm eased in from where the back's turn leaves it)
        foreach(var index in Subtree(body, pose, upper)) {
            var bone = BoneAt(pose, index, hkaPose.PropagateOrNot.DontPropagate);
            if(bone != null) turned[index] = *bone;
        }
        if(Read(pose, upper, out var lifted, out _)) shoulder = lifted;
        var away = goal - shoulder;
        if(away.Length() > length * 0.98f) goal = shoulder + Vector3.Normalize(away) * (length * 0.98f);
        handPoser.PlaceArm(body, pose.Live, side, goal, fingers, palm, guide?.Elbow ?? new Vector3(outward * 0.6f, -1f, -0.2f), 0, put, touched);
        handPoser.GripFingersPose(body, pose, side, touched, 0.6f);
        Arms.BlendArm(body, pose, Subtree(body, pose, upper), turned, touched, share);
        foreach(var (index, start) in starts) {
            var bone = BoneAt(pose, index, hkaPose.PropagateOrNot.DontPropagate);
            if(bone != null) handFrame.RememberAfterHands(body, who, index, start, *bone, touched.Contains(index));
        }
    }

    /// <summary>(The bone update, once nothing more moves your arm) the marker put in your hand as it has ended up: placed
    /// sooner, what holds arms inside their joints' ranges took the hand away from under it.</summary>
    internal unsafe void Grip() {
        var who = self();
        if(holding is not { } held || who == 0 || weight < 0.35f) return;
        var pose = Pose(who, out _);
        if(pose == null) return;
        var body = BodyFor(who);
        if(!Read(pose, BoneIndex(body, pose, held.Side == 0 ? "j_te_l" : "j_te_r"), out var wrist, out _) ||
           !handPoser.PalmNormal(body, pose, held.Side, out var palm, out var fingers, out _)) return;
        var grip = wrist + fingers * 1.2f + palm * 0.02f;
        Put(who, grip, SafeNormal(held.At - grip, -held.Normal));
    }

    private void Rest() {
        weight = 0;
        aim = null;
        lean.Upright();
        guided.Afresh();
    }

    private bool OnLeft(nint who, Vector3 spot) =>
        Root(who, out var at, out var turn, out _) && Vector3.Transform(spot - at, Quaternion.Inverse(turn)).X > 0.12f;

    /// <summary>Where the pen is, in the model's own space: a spot of the body where it is now, or a spot in the world.</summary>
    private bool Posed(nint who, Body body, PoseView pose, SkinCloud cloud, InkTip tip, out Vector3 at, out Vector3 normal) {
        at = normal = default;
        if(tip.Skin is not { } point) {
            if(!Root(who, out var stands, out var turned, out var scale)) return false;
            var back = Quaternion.Inverse(turned);
            at = Vector3.Transform(tip.At - stands, back) / scale;
            normal = SafeNormal(Vector3.Transform(tip.Normal, back), Vector3.UnitZ);
            return true;
        }
        var all = 0f;
        for(var k = 0; k < point.Bones.Length; k++) {
            var slot = cloud.BoneNames.IndexOf(book.Skin.Bone(point.Bones[k]));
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
