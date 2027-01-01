using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Aftertouch.Render;
using Aftertouch.Scheduler;
using TerraFX.Interop.DirectX;

namespace GrabbySlappy;

/// <summary>One drawing for the picture: its lines, its bones as they are now (from rest to the world round the anchor).</summary>
internal readonly record struct InkPage(InkSheet Sheet, Matrix4x4[] Bones, Vector3 Anchor);

/// <summary>One moment of the drawings for the picture: on your skin, on things, and the camera.</summary>
internal sealed record InkFrame(InkPage? Skin, InkPlate[] Walls, Vector3 Eye, long At, Matrix4x4? Through) : IOverlayFrame {
    IOverlayFrame IOverlayFrame.Seen(Matrix4x4 through, Vector3 eye) => this with { Through = through, Eye = eye };
}

/// <summary>The drawings' side on the graphics card: their meshes, drawn by a renderer of their own.</summary>
internal sealed unsafe class InkGpu(nint device) : IDisposable {
    private readonly LatestJob<BatchRenderer> making = new(unwanted => unwanted.Dispose());
    private readonly OverlayGate.Rest rest = new();
    private readonly InkMeshes skin = new(device);
    private readonly InkWallsGpu walls = new(device);
    private readonly List<BatchPiece> pieces = new();   // (filled anew each frame)
    private BatchRenderer? renderer;

    /// <summary>Its trouble is only its own: left off for a while, then tried again. A device that's gone is the caller's.</summary>
    public bool Draw(ID3D11DeviceContext* immediate, ID3D11Texture2D* backbuffer, ID3D11Texture2D* sceneDepth, Vector2 sceneSize, InkFrame frame) {
        var now = Environment.TickCount64;
        if(rest.On(now)) return false;
        try {
            if(frame.Through is not { } through) return false;
            // (the paint first: it's behind you, mostly)
            var drew = frame.Walls.Length > 0 && walls.Draw(immediate, backbuffer, sceneDepth, sceneSize, frame.Walls, through, frame.Eye);
            if(frame.Skin is not { } worn) return drew;
            var on = device;
            if(renderer == null && !making.TryTake(out renderer)) {
                making.TryStart(() => new BatchRenderer((ID3D11Device*)on));
                return drew;
            }
            return Page(immediate, backbuffer, sceneDepth, sceneSize, frame, worn) || drew;
        } catch(Exception ex) when(((ID3D11Device*)device)->GetDeviceRemovedReason().SUCCEEDED) {
            rest.Start(now);
            skin.Again();
            walls.Again();
            Log.Warning(ex, "[ink] the drawing can't be drawn here: left off for a while");
            return false;
        }
    }

    // (all its patches in one pass: one at a time, each cost the card a picture of its own)
    private bool Page(ID3D11DeviceContext* immediate, ID3D11Texture2D* backbuffer, ID3D11Texture2D* sceneDepth, Vector2 sceneSize, InkFrame frame, InkPage page) {
        skin.Follow(page.Sheet);
        pieces.Clear();
        foreach(var patch in page.Sheet.Patches) {
            if(!skin.TryGet(patch.Key, out var made)) continue;
            var c = patch.Key.Colour;
            var posed = made.Pose(page.Bones, out var from);
            pieces.Add(new BatchPiece {
                Mesh = made.Mesh, Bones = posed, Anchor = page.Anchor + from, Tint = new Vector4((c & 255) / 255f, (c >> 8 & 255) / 255f, (c >> 16 & 255) / 255f, 1f),
            });
        }
        return renderer!.Draw(immediate, backbuffer, sceneDepth, sceneSize, frame.Through!.Value, frame.Eye, CollectionsMarshal.AsSpan(pieces));
    }

    public void ReleaseTargets() {
        renderer?.ReleaseTargets();
        walls.ReleaseTargets();
    }

    /// <summary>False: something's still being made with the device, which is left to it then.</summary>
    public bool Drain(TimeSpan patience) => making.Drain(patience) & skin.Drain(patience) & walls.Drain(patience);

    public void Dispose() {
        skin.Forget();
        walls.Dispose();
        renderer?.Dispose();
        renderer = null;
    }
}
