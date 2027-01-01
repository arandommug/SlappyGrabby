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

    public bool Draw(ID3D11DeviceContext* immediate, ID3D11Texture2D* backbuffer, ID3D11Texture2D* sceneDepth, Vector2 sceneSize,
        InkPlate[] plates, in Matrix4x4 through, Vector3 eye) {
        var on = device;
        if(renderer == null && !making.TryTake(out renderer)) {
            making.TryStart(() => new DecalRenderer((ID3D11Device*)on));
            return false;
        }
        if(!ReferenceEquals(seen, plates)) Follow(immediate, plates);
        return renderer!.Draw(immediate, backbuffer, sceneDepth, sceneSize, through, eye, decals);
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
                held.Image.Write(immediate, plate.Image.Pixels);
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
