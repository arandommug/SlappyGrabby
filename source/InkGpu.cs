using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Aftertouch.Render;
using Aftertouch.Scheduler;
using TerraFX.Interop.DirectX;

namespace GrabbySlappy;

/// <summary>One moment of the drawing for the picture: its lines, the bones as they are now (from rest to the world round the
/// anchor) and the camera.</summary>
internal sealed record InkFrame(InkSheet Sheet, Matrix4x4[] Bones, Vector3 Anchor, Vector3 Eye, long At, Matrix4x4? Through) : IOverlayFrame {
    IOverlayFrame IOverlayFrame.Seen(Matrix4x4 through, Vector3 eye) => this with { Through = through, Eye = eye };
}

/// <summary>The drawing's side on the graphics card: a mesh for each patch, made beside the frame, and drawn by a renderer of
/// its own. While a patch's new mesh is being made, the one before it is shown.</summary>
internal sealed unsafe class InkGpu(nint device) : IDisposable {
    private sealed class Made(InkPatch patch, SkinnedMesh mesh, int[] bones) {
        public readonly InkPatch Patch = patch;
        public readonly SkinnedMesh Mesh = mesh;
        public readonly int[] Bones = bones;
        // (in turn: the renderer knows a new pose by it being another array)
        private readonly Matrix4x4[][] pose = { new Matrix4x4[InkMesh.Bones], new Matrix4x4[InkMesh.Bones] };
        private int turn;

        public Matrix4x4[] Pose(Matrix4x4[] all) {
            var now = pose[turn ^= 1];
            for(var i = 0; i < Bones.Length; i++) now[i] = all[Bones[i]];
            return now;
        }
    }

    private static readonly Vector4 Colour = new(0.95f, 0.05f, 0.35f, 1f);

    private readonly LatestJob<OverlayRenderer> making = new(unwanted => unwanted.Dispose());
    private readonly LatestJob<List<Made>> meshing = new(unwanted => { foreach(var one in unwanted) one.Mesh.Dispose(); });
    private readonly OverlayGate.Rest rest = new();
    private readonly Dictionary<long, Made> shown = new();
    private OverlayRenderer? renderer;
    private InkSheet? seen;
    private bool upToDate;

    /// <summary>Its trouble is only its own: left off for a while, then tried again. A device that's gone is the caller's.</summary>
    public bool Draw(ID3D11DeviceContext* immediate, ID3D11Texture2D* backbuffer, ID3D11Texture2D* sceneDepth, Vector2 sceneSize, InkFrame frame) {
        var now = Environment.TickCount64;
        if(rest.On(now)) return false;
        try {
            if(frame.Through is not { } through) return false;
            var on = device;
            if(renderer == null && !making.TryTake(out renderer)) {
                making.TryStart(() => new OverlayRenderer((ID3D11Device*)on));
                return false;
            }
            Follow(frame.Sheet);
            var drew = false;
            foreach(var patch in frame.Sheet.Patches) {
                if(!shown.TryGetValue(patch.Cell, out var made)) continue;
                drew |= renderer!.Draw(immediate, backbuffer, sceneDepth, sceneSize, new OverlayFrame {
                    Mesh = made.Mesh, Bones = made.Pose(frame.Bones), AtOnce = true, Generation = frame.Sheet.Generation, Anchor = frame.Anchor, Tint = Colour,
                    ViewProjection = through, Camera = frame.Eye, Time = Stopwatch.GetTimestamp(),
                });
            }
            return drew;
        } catch(Exception ex) when(((ID3D11Device*)device)->GetDeviceRemovedReason().SUCCEEDED) {
            rest.Start(now);
            upToDate = false;
            Log.Warning(ex, "[ink] the drawing can't be drawn here: left off for a while");
            return false;
        }
    }

    /// <summary>The meshes kept up with the drawing: what's made taken in, what's gone let go of, what's new asked for.</summary>
    private void Follow(InkSheet sheet) {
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
                if(shown.TryGetValue(one.Patch.Cell, out var old)) old.Mesh.Dispose();
                shown[one.Patch.Cell] = one;
            }
        }
        if(!upToDate && !meshing.Busy) Ask(sheet);
    }

    private void Ask(InkSheet sheet) {
        var stale = new List<InkPatch>();
        foreach(var patch in sheet.Patches)
            if(!shown.TryGetValue(patch.Cell, out var made) || !ReferenceEquals(made.Patch, patch)) stale.Add(patch);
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
                    all.Add(new Made(patch, new SkinnedMesh((ID3D11Device*)on, vertices, indices, InkMesh.Bones), bones));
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
        var there = new HashSet<long>();
        foreach(var patch in sheet.Patches) there.Add(patch.Cell);
        foreach(var (cell, made) in shown) {
            if(there.Contains(cell)) continue;
            made.Mesh.Dispose();
            shown.Remove(cell);
        }
    }

    private void Forget() {
        foreach(var made in shown.Values) made.Mesh.Dispose();
        shown.Clear();
    }

    public void ReleaseTargets() => renderer?.ReleaseTargets();

    /// <summary>False: something's still being made with the device, which is left to it then.</summary>
    public bool Drain(TimeSpan patience) => making.Drain(patience) & meshing.Drain(patience);

    public void Dispose() {
        Forget();
        renderer?.Dispose();
        renderer = null;
    }
}
