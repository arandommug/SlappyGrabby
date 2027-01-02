using System;
using System.Collections.Generic;
using System.Numerics;
using Aftertouch.Render;
using Aftertouch.Scheduler;
using TerraFX.Interop.DirectX;

namespace GrabbySlappy;

/// <summary>The paint on things, on the graphics card's side: a picture for each square of it, sent again when it's
/// changed, and put onto what the scene has there.</summary>
internal sealed unsafe class InkWallsGpu(nint device) : IDisposable {
    private readonly LatestJob<DecalRenderer> making = new(unwanted => unwanted.Dispose());
    private readonly Dictionary<(int, int, int), (DecalImage Image, InkTileImage? Sent)> images = new();
    private readonly HashSet<(int, int, int)> there = new();
    private InkPlate[]? seen;
    private Decal[] decals = [];
    private DecalRenderer? renderer;

    /// <summary>The renderer is there. False: it's being made.</summary>
    public bool Ready() {
        if(renderer != null || making.TryTake(out renderer)) return true;
        var on = device;
        making.TryStart(() => new DecalRenderer((ID3D11Device*)on));
        return false;
    }

    // (all three once Ready)

    /// <summary>Onto the finished picture.</summary>
    public bool Draw(ID3D11DeviceContext* immediate, ID3D11Texture2D* backbuffer, ID3D11Texture2D* sceneDepth, Vector2 sceneSize,
        InkPlate[] plates, in Matrix4x4 through, Vector3 eye) =>
        renderer!.Draw(immediate, backbuffer, sceneDepth, sceneSize, through, eye, Decals(immediate, plates));

    /// <summary>Into the surfaces' own colours, before they're lit.</summary>
    public void Paint(ID3D11DeviceContext* immediate, ID3D11Texture2D* colours, ID3D11Texture2D* sceneDepth, Vector2 used,
        InkPlate[] plates, in Matrix4x4 through, Vector3 eye, float reflects) =>
        renderer!.DrawColours(immediate, colours, sceneDepth, used, through, eye, Decals(immediate, plates), reflects);

    /// <summary>What glows, into the scene's light.</summary>
    public void Shine(ID3D11DeviceContext* immediate, ID3D11Texture2D* light, ID3D11Texture2D* sceneDepth, Vector2 used,
        InkPlate[] plates, in Matrix4x4 through, Vector3 eye, float strength) =>
        renderer!.DrawGlow(immediate, light, sceneDepth, used, through, eye, Decals(immediate, plates), strength);

    private ReadOnlySpan<Decal> Decals(ID3D11DeviceContext* immediate, InkPlate[] plates) {
        if(!ReferenceEquals(seen, plates)) Follow(immediate, plates);
        return decals;
    }

    // (the drawing changed: what's new or painted on sent, what's gone let go of)
    private void Follow(ID3D11DeviceContext* immediate, InkPlate[] plates) {
        if(decals.Length != plates.Length) decals = new Decal[plates.Length];
        there.Clear();
        for(var i = 0; i < plates.Length; i++) {
            var plate = plates[i];
            there.Add(plate.Key);
            if(!images.TryGetValue(plate.Key, out var held)) images[plate.Key] = held = (new DecalImage((ID3D11Device*)device, InkTile.Side), null);
            if(!ReferenceEquals(held.Sent, plate.Image)) {
                held.Image.Write(immediate, plate.Image.Pixels.AsSpan(0, InkTile.Bytes), plate.Image.Pixels.AsSpan(InkTile.Bytes));
                images[plate.Key] = (held.Image, plate.Image);
            }
            decals[i] = new Decal {
                Image = held.Image, Corner = plate.Corner, Right = plate.Right, Up = plate.Up, Normal = plate.Normal,
                Width = InkWall.TileWide, Behind = InkWall.Behind, Front = InkWall.Front,
            };
        }
        foreach(var (key, held) in images) {
            if(there.Contains(key)) continue;
            held.Image.Dispose();
            images.Remove(key);
        }
        seen = plates;
    }

    /// <summary>The card's trouble: all of it sent anew.</summary>
    internal void Again() {
        Forget();
        seen = null;
    }

    public void ReleaseTargets() => renderer?.ReleaseTargets();

    public bool Drain(TimeSpan patience) => making.Drain(patience);

    private void Forget() {
        foreach(var (image, _) in images.Values) image.Dispose();
        images.Clear();
    }

    public void Dispose() {
        Forget();
        renderer?.Dispose();
        renderer = null;
    }
}
