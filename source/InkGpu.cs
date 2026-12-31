using System;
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

/// <summary>The drawing's side on the graphics card: its mesh made beside the frame and drawn by a renderer of its own. While a
/// longer drawing's mesh is being made, the one before it is shown.</summary>
internal sealed unsafe class InkGpu(nint device) : IDisposable {
    private sealed record Made(InkSheet Sheet, SkinnedMesh Mesh);

    private static readonly Vector4 Colour = new(0.95f, 0.05f, 0.35f, 1f);

    private readonly LatestJob<OverlayRenderer> making = new(unwanted => unwanted.Dispose());
    private readonly LatestJob<Made> meshing = new(unwanted => unwanted.Mesh.Dispose());
    private readonly OverlayGate.Rest rest = new();
    private OverlayRenderer? renderer;
    private Made? shown;

    /// <summary>Its trouble is only its own: left off for a while, then tried again. A device that's gone is the caller's.</summary>
    public bool Draw(ID3D11DeviceContext* immediate, ID3D11Texture2D* backbuffer, ID3D11Texture2D* sceneDepth, Vector2 sceneSize, InkFrame frame) {
        var now = Environment.TickCount64;
        if(rest.On(now)) return false;
        try {
            return Drawn(immediate, backbuffer, sceneDepth, sceneSize, frame);
        } catch(Exception ex) when(((ID3D11Device*)device)->GetDeviceRemovedReason().SUCCEEDED) {
            rest.Start(now);
            Log.Warning(ex, "[ink] the drawing can't be drawn here: left off for a while");
            return false;
        }
    }

    private bool Drawn(ID3D11DeviceContext* immediate, ID3D11Texture2D* backbuffer, ID3D11Texture2D* sceneDepth, Vector2 sceneSize, InkFrame frame) {
        if(frame.Through is not { } through) return false;
        var on = device;
        if(renderer == null && !making.TryTake(out renderer)) {
            making.TryStart(() => new OverlayRenderer((ID3D11Device*)on));
            return false;
        }
        if(meshing.TryTake(out var made) && made != null) {
            shown?.Mesh.Dispose();
            shown = made;
        }
        var sheet = frame.Sheet;
        if(!ReferenceEquals(shown?.Sheet, sheet) && !meshing.Busy) meshing.TryStart(() => {
            var (vertices, indices) = InkMesh.Build(sheet);
            return new Made(sheet, new SkinnedMesh((ID3D11Device*)on, vertices, indices, InkSheet.BoneSlots));
        });
        if(shown == null || shown.Sheet.Generation != sheet.Generation) return false;
        return renderer!.Draw(immediate, backbuffer, sceneDepth, sceneSize, new OverlayFrame {
            Mesh = shown.Mesh, Bones = frame.Bones, AtOnce = true, Generation = sheet.Generation, Anchor = frame.Anchor, Tint = Colour,
            ViewProjection = through, Camera = frame.Eye, Time = Stopwatch.GetTimestamp(),
        });
    }

    public void ReleaseTargets() => renderer?.ReleaseTargets();

    /// <summary>False: something's still being made with the device, which is left to it then.</summary>
    public bool Drain(TimeSpan patience) => making.Drain(patience) & meshing.Drain(patience);

    public void Dispose() {
        shown?.Mesh.Dispose();
        shown = null;
        renderer?.Dispose();
        renderer = null;
    }
}
