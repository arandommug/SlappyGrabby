using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Aftertouch.Render;
using Aftertouch.Scheduler;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using TerraFX.Interop.DirectX;

namespace GrabbySlappy;

/// <summary>One drawing for the picture: its lines, its bones as they are now (from rest to the world round the anchor).</summary>
internal readonly record struct InkPage(InkSheet Sheet, Matrix4x4[] Bones, Vector3 Anchor);

/// <summary>One moment of the drawings for the picture: on your skin, on things, and the camera.</summary>
internal sealed record InkFrame(InkPage? Skin, InkPlate[] Walls, Vector3 Eye, long At, Matrix4x4? Through) : IOverlayFrame {
    IOverlayFrame IOverlayFrame.Seen(Matrix4x4 through, Vector3 eye) => this with { Through = through, Eye = eye };
}

/// <summary>The drawings' side on the graphics card: their meshes and paint, put into the game's picture by renderers of their own.
/// Paint on things goes into the surfaces' colours for the game to light (<see cref="Paint"/>, <see cref="Shine"/>); what's on your
/// skin goes on once the game has coloured the scene (<see cref="Cover"/>), since it colours you with textures of its own.</summary>
internal sealed unsafe class InkGpu(nint device) : IDisposable {
    /// <summary>How much light of its own ink that glows is given.</summary>
    private const float Glowing = 1.5f;
    /// <summary>How much of the light on it ink sends back. A screen's pure colours as they stand would send nearly all, and
    /// stand out like lamps beside skin or plaster, hardly told from ink that glows.</summary>
    private const float Reflects = 0.55f;

    private readonly LatestJob<BatchRenderer> making = new(unwanted => unwanted.Dispose());
    private readonly OverlayGate.Rest rest = new();
    private readonly InkMeshes skin = new(device);
    private readonly InkWallsGpu walls = new(device);
    private readonly List<BatchPiece> pieces = new();   // (filled anew each time)
    private BatchRenderer? renderer;
    private bool onThings, onSkin;                     // (this frame's paint on things, and on you, is in the picture)

    private bool Alive => ((ID3D11Device*)device)->GetDeviceRemovedReason().SUCCEEDED;

    /// <summary>The paint on things, into the surfaces' own colours, which no light is on yet: the game lights it as it does them.</summary>
    public void Paint(ID3D11DeviceContext* immediate, ID3D11Texture2D* sceneDepth, Vector2 used, InkFrame frame) {
        onThings = onSkin = false;
        var colours = Surface(2);
        if(colours == null || rest.On(Environment.TickCount64) || frame.Through is not { } through) return;
        try {
            if(!Ready(frame)) return;
            if(frame.Walls.Length > 0) walls.Paint(immediate, colours, sceneDepth, used, frame.Walls, through, frame.Eye, Reflects);
            onThings = true;
        } catch(Exception ex) when(Alive) {
            Failed(ex);
        }
    }

    /// <summary>What glows of the paint on things, into the light the game has gathered on the scene: it shines by itself.</summary>
    public void Shine(ID3D11DeviceContext* immediate, ID3D11Texture2D* light, ID3D11Texture2D* sceneDepth, Vector2 used, InkFrame frame) {
        if(!onThings || frame.Walls.Length == 0 || rest.On(Environment.TickCount64) || frame.Through is not { } through) return;
        try {
            // (the light given is dimmed by the colour it falls on, like any: made up for)
            walls.Shine(immediate, light, sceneDepth, used, frame.Walls, through, frame.Eye, Glowing / Reflects);
        } catch(Exception ex) when(Alive) {
            Failed(ex);
        }
    }

    /// <summary>What's on your skin, over the scene the game has just coloured: over whatever it coloured you with, lit as there.</summary>
    public void Cover(ID3D11DeviceContext* immediate, ID3D11Texture2D* picture, ID3D11Texture2D* sceneDepth, Vector2 used, InkFrame frame) {
        var colours = Surface(2);
        if(frame.Skin is not { } page || colours == null || rest.On(Environment.TickCount64) || frame.Through is not { } through) return;
        try {
            if(!Ready(frame)) return;
            var all = Pieces(page);
            var surfaces = new SceneSurfaces { Picture = picture, Colours = colours, Facing = Surface(0), Plain = Surface(4), Material = Surface(1) };
            if(surfaces.Facing == null || surfaces.Plain == null || surfaces.Material == null) return;
            renderer!.DrawShaded(immediate, surfaces, sceneDepth, used, through, frame.Eye, all, Reflects);
            renderer.DrawShine(immediate, picture, sceneDepth, used, through, frame.Eye, all, Glowing);
            onSkin = true;
        } catch(Exception ex) when(Alive) {
            Failed(ex);
        }
    }

    /// <summary>Onto the finished picture, in its own colours: only what didn't get into the scene this frame, where the game's
    /// moments for it weren't come by. True: the ink is in the picture, one way or the other.
    /// <para>Its trouble is only its own: left off for a while, then tried again. A device that's gone is the caller's.</para></summary>
    public bool Draw(ID3D11DeviceContext* immediate, ID3D11Texture2D* backbuffer, ID3D11Texture2D* sceneDepth, Vector2 sceneSize, InkFrame frame) {
        var (things, worn) = (!onThings && frame.Walls.Length > 0, onSkin ? null : frame.Skin);
        var there = onThings || onSkin;
        onThings = onSkin = false;
        if(!things && worn == null) return there;
        if(rest.On(Environment.TickCount64) || frame.Through is not { } through) return there;
        try {
            if(!Ready(frame)) return there;
            if(things) there |= walls.Draw(immediate, backbuffer, sceneDepth, sceneSize, frame.Walls, through, frame.Eye);
            if(worn is { } page) there |= renderer!.Draw(immediate, backbuffer, sceneDepth, sceneSize, through, frame.Eye, Pieces(page));
            return there;
        } catch(Exception ex) when(Alive) {
            Failed(ex);
            return there;
        }
    }

    // (the renderers it takes: made on another thread, the first time they're wanted)
    private bool Ready(InkFrame frame) {
        var ready = frame.Walls.Length == 0 || walls.Ready();
        if(frame.Skin == null || renderer != null || making.TryTake(out renderer)) return ready;
        var on = device;
        making.TryStart(() => new BatchRenderer((ID3D11Device*)on));
        return false;
    }

    private void Failed(Exception ex) {
        rest.Start(Environment.TickCount64);
        skin.Again();
        walls.Again();
        Log.Warning(ex, "[ink] the drawing can't be drawn here: left off for a while");
    }

    // (the game's buffers of the scene's surfaces: 0 which way each pixel faces, 1 what it's made of, 2 its colour, 4 the facing without patterns)
    private static ID3D11Texture2D* Surface(int number) {
        var targets = RenderTargetManager.Instance();
        if(targets == null) return null;
        var buffer = targets->GBuffers[number].Value;
        return buffer == null ? null : (ID3D11Texture2D*)buffer->D3D11Texture2D;
    }

    // (all its patches in one pass: one at a time, each cost the card a picture of its own)
    private ReadOnlySpan<BatchPiece> Pieces(InkPage page) {
        skin.Follow(page.Sheet);
        pieces.Clear();
        foreach(var patch in page.Sheet.Patches) {
            if(!skin.TryGet(patch.Key, out var made)) continue;
            var c = patch.Key.Colour;
            var posed = made.Pose(page.Bones, out var from);
            pieces.Add(new BatchPiece {
                Mesh = made.Mesh, Bones = posed, Anchor = page.Anchor + from, Tint = new Vector4((c & 255) / 255f, (c >> 8 & 255) / 255f, (c >> 16 & 255) / 255f, 1f), Glows = (c & InkStyle.Neon) != 0,
            });
        }
        return CollectionsMarshal.AsSpan(pieces);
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
