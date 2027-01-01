using System;
using System.Collections.Generic;
using System.Numerics;
using Aftertouch.Render;
using Aftertouch.Scheduler;
using TerraFX.Interop.DirectX;

namespace GrabbySlappy;

/// <summary>One drawing's meshes on the graphics card, one for each patch, made beside the frame. While a patch's new mesh is
/// being made, the one before it is shown.</summary>
internal sealed unsafe class InkMeshes(nint device) {
    internal sealed class Made(InkPatch patch, SkinnedMesh mesh, int[] bones) {
        public InkPatch Patch { get; } = patch;
        public SkinnedMesh Mesh { get; } = mesh;
        private readonly Matrix4x4[] pose = new Matrix4x4[mesh.BoneCount];

        /// <summary>The patch's bones, measured from where it is now (<paramref name="from"/>, to be added to the drawing's
        /// anchor): the renderer drops a mesh whose anchor is behind the camera, and tells its depth from the way to it.</summary>
        public Matrix4x4[] Pose(Matrix4x4[] all, out Vector3 from) {
            var first = Patch.Lines[0].To;
            from = Vector3.Transform(first.At, all[first.Bones[0]]);
            for(var i = 0; i < bones.Length; i++) {
                pose[i] = all[bones[i]];
                pose[i].Translation -= from;
            }
            return pose;
        }
    }

    private readonly LatestJob<List<Made>> meshing = new(unwanted => { foreach(var one in unwanted) one.Mesh.Dispose(); });
    private readonly Dictionary<(long, uint), Made> shown = new();
    private InkSheet? seen;
    private bool upToDate;

    internal bool TryGet((long, uint) patch, out Made made) => shown.TryGetValue(patch, out made!);

    /// <summary>Asked for again: what was being made went wrong.</summary>
    internal void Again() => upToDate = false;

    /// <summary>The meshes kept up with the drawing: what's made taken in, what's gone let go of, what's new asked for.</summary>
    internal void Follow(InkSheet sheet) {
        if(!ReferenceEquals(seen, sheet)) {
            if(seen != null && seen.Generation != sheet.Generation) {
                meshing.Invalidate();   // (wiped: what's being made is of the old one, its bones' places too)
                Forget();
            }
            seen = sheet;
            upToDate = false;
            Trim(sheet);
        }
        if(meshing.TryTake(out var made) && made != null) {
            foreach(var one in made) {
                if(shown.TryGetValue(one.Patch.Key, out var old)) old.Mesh.Dispose();
                shown[one.Patch.Key] = one;
            }
        }
        if(!upToDate && !meshing.Busy) Ask(sheet);
    }

    private void Ask(InkSheet sheet) {
        var stale = new List<InkPatch>();
        foreach(var patch in sheet.Patches)
            if(!shown.TryGetValue(patch.Key, out var made) || !ReferenceEquals(made.Patch, patch)) stale.Add(patch);
        if(stale.Count == 0) {
            upToDate = true;
            return;
        }
        var on = device;
        meshing.TryStart(() => {
            var all = new List<Made>(stale.Count);
            try {
                foreach(var patch in stale) {
                    var (vertices, indices, bones) = InkMesh.Build(patch);
                    all.Add(new Made(patch, new SkinnedMesh((ID3D11Device*)on, vertices, indices, Math.Max(bones.Length, 1)), bones));
                }
            } catch {
                foreach(var one in all) one.Mesh.Dispose();
                throw;
            }
            return all;
        });
    }

    private void Trim(InkSheet sheet) {
        if(shown.Count == 0) return;
        var there = new HashSet<(long, uint)>();
        foreach(var patch in sheet.Patches) there.Add(patch.Key);
        foreach(var (key, made) in shown) {
            if(there.Contains(key)) continue;
            made.Mesh.Dispose();
            shown.Remove(key);
        }
    }

    internal void Forget() {
        foreach(var made in shown.Values) made.Mesh.Dispose();
        shown.Clear();
        upToDate = false;
    }

    internal bool Drain(TimeSpan patience) => meshing.Drain(patience);
}
