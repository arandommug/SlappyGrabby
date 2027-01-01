using System;
using System.Numerics;
using Ape.Posing;

namespace GrabbySlappy;

/// <summary>How far your back goes forward or back for the marker: the arm guide's lean, or more where a thing needs it, eased.</summary>
internal sealed class InkLean {
    private const float Most = 40f * MathF.PI / 180f, Back = 12f * MathF.PI / 180f;
    private const float Speed = 60f * MathF.PI / 180f;   // (a second, at most)
    private const float Stretched = 0.86f, Crowded = 0.55f;   // (of the arm's length off the shoulder: further, you bend to it; nearer, you give it room)
    private static readonly string[] Spine = ["j_sebo_a", "j_sebo_b", "j_sebo_c"];
    private static readonly float[] Shares = [0.4f, 0.35f, 0.25f];

    private float pitch;

    internal void Upright() => pitch = 0;

    /// <summary>(The bone update, the trunk as the game had it.) Radians forward, all of it, for a wrist wanted there (model
    /// space).</summary>
    /// <param name="guided">What the arm's guide leans by itself.</param>
    internal unsafe float Step(Body body, PoseView pose, Quaternion heading, Vector3 shoulder, Vector3 wrist, float length, float guided, bool onThing, float dt) {
        Span<Vector3> pivots = stackalloc Vector3[3];
        for(var i = 0; i < 3; i++) if(!Read(pose, BoneIndex(body, pose, Spine[i]), out pivots[i], out _)) return pitch;
        var far = Vector3.Distance(shoulder, wrist);
        var way = Vector3.Transform(SafeNormal(wrist - shoulder, Vector3.UnitZ), Quaternion.Inverse(heading));
        // (bending takes the shoulder forward and down: nothing to be had of it for a spot above or beside you)
        var helps = Math.Clamp((way.Z - MathF.Max(way.Y, 0) * 0.7f) * 1.6f, 0, 1);
        var want = guided;
        if(onThing && far > length * Stretched)
            want = MathF.Max(guided, helps * BodyReach.PitchForReach(pivots, Shares, Vector3.Transform(Vector3.UnitX, heading), shoulder, wrist, length * Stretched, Most));
        else if(onThing && far < length * Crowded)
            want = guided - Back * Math.Clamp(1 - far / (length * Crowded), 0, 1) * Math.Clamp(way.Z * 2, 0, 1);
        want = Math.Clamp(want, -Back, Most);
        return pitch += Math.Clamp(want - pitch, -Speed * dt, Speed * dt);
    }
}
