using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>Your own skin under a place on the screen, as a dot of ink at rest.</summary>
internal sealed class InkSkin(InkBook book, InkStyle style, SkinPicker picker, Func<nint> self) {
    private static readonly string[] ArmBoneStarts = { "j_ude", "j_te_", "n_hij", "n_hte", "j_oya", "j_hito", "j_naka", "j_kusu", "j_ko_" };

    private readonly nint[] only = new nint[1];
    private readonly Dictionary<int, float> carried = new();
    private readonly List<KeyValuePair<int, float>> most = new();

    /// <param name="without">Your arms to pick straight through, a bit each: 1 left, 2 right.</param>
    internal bool Pick(Vector2 spot, int without, out InkPoint point) {
        point = default;
        only[0] = self();
        return only[0] != 0 && CameraPosition(out var camera) &&
               // (as no hand: a grab picks through the arm of the hand that grabs, a marker's to draw on either. Exactly there:
               // ink needs the spot on the surface, and looking beside it for a point to grab is work thrown away)
               picker.MeshPickPast(without, spot, camera, only, out var actor, out _, out _, out _, out var hit, -1, exact: true) && actor == only[0] && TryPoint(hit, out point);
    }

    /// <summary>Which arm a dot's on: 0 left, 1 right, -1 neither.</summary>
    internal int ArmOf(in InkPoint point) {
        var bone = book.Skin.Bone(point.Bones[0]);
        foreach(var start in ArmBoneStarts)
            if(bone.StartsWith(start, StringComparison.Ordinal)) return bone.EndsWith("_l", StringComparison.Ordinal) ? 0 : bone.EndsWith("_r", StringComparison.Ordinal) ? 1 : -1;
        return -1;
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
            bones[i] = book.Skin.BoneSlot(cloud.BoneNames[most[i].Key]);
            if(bones[i] < 0) return false;
            weights[i] = most[i].Value / total;
        }
        point = new(at, Vector3.Normalize(normal), bones, weights, style.Packed, style.Half);
        return true;
    }
}
