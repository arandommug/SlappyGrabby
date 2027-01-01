using System;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>How far you can draw: your arm, the marker and a lean, from the top of your back.</summary>
internal sealed class InkReach(Func<nint> self) {
    private const float Beyond = 0.5f;   // (m past the arm: the shoulder's width, the marker and what a lean adds)

    /// <summary>Is that spot in the world near enough.</summary>
    internal bool Within(Vector3 point) => Round(out var chest, out var far) && Vector3.Distance(chest, point) <= far;

    /// <summary>What's within reach: everywhere no further than that from there.</summary>
    internal unsafe bool Round(out Vector3 chest, out float far) {
        (chest, far) = (default, 0);
        var who = self();
        if(who == 0 || !Root(who, out var at, out var turn, out var scale)) return false;
        var pose = Pose(who, out _);
        if(pose == null) return false;
        var body = BodyFor(who);
        if(!Read(pose, BoneIndex(body, pose, "j_sebo_a"), out var waist, out _) || !Read(pose, BoneIndex(body, pose, "j_kubi"), out var neck, out _) ||
           !Read(pose, BoneIndex(body, pose, "j_ude_a_r"), out var shoulder, out _) || !Read(pose, BoneIndex(body, pose, "j_ude_b_r"), out var elbow, out _) ||
           !Read(pose, BoneIndex(body, pose, "j_te_r"), out var hand, out _)) return false;
        // (from the waist and the back's length, not where the neck is now: leaning mustn't take you further)
        chest = at + Vector3.Transform((waist + Vector3.UnitY * Vector3.Distance(waist, neck)) * scale, turn);
        var arm = (Vector3.Distance(shoulder, elbow) + Vector3.Distance(elbow, hand)) * scale.Y;
        far = arm + Beyond;
        return true;
    }
}
