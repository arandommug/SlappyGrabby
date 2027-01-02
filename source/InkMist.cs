using System;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>The spray can: what a puff of it leaves, thick in the middle, thin and speckled at the edge, and building up
/// the longer it's held there.</summary>
internal sealed class InkMist(InkBook book, InkStyle style, InkSkin skin) {
    private const float Flow = 3.5f;           // (how fast a wall fills, at full strength: about covered in a second held still)
    private const long SkinEvery = 33;         // (ms: on your skin each puff is a pick and some dots kept, so not every frame)
    private const float Soft = 0.055f;         // (each of a skin puff's soft patches, at full strength)
    private const float Grain = 0.0006f;       // (m: half a droplet's width on your skin)
    private const int Patches = 3, Grains = 6; // (a puff, on your skin)

    private readonly Random random = new();
    private readonly Vector2[] offsets = new Vector2[Patches + Grains];
    private readonly (int Tri, Vector3 Bary)[] found = new (int, Vector3)[Patches + Grains];
    private long sprayed, puffed;

    /// <summary>On a thing, at a spot of it; <paramref name="from"/>: where it was last, to leave no gaps along the way.</summary>
    internal void Thing(Vector3 at, Vector3 normal, Vector3? from) {
        var now = Environment.TickCount64;
        var lapse = Math.Clamp(now - sprayed, 8, 50) / 1000f;
        sprayed = now;
        // (moved along: the same paint spread over the way, so a quick pass is a faint one)
        var start = from ?? at;
        var puffs = Math.Clamp((int)MathF.Ceiling(Vector3.Distance(start, at) / (style.SprayReach * 0.4f)), 1, 12);
        for(var i = 1; i <= puffs; i++) book.Spray(Vector3.Lerp(start, at, i / (float)puffs), normal, style.SprayReach, Flow * style.Opacity * lapse / puffs, style.Dye);
    }

    /// <summary>On your skin under a place on the screen: a few soft patches and fine droplets round them.</summary>
    /// <returns>Where it was aimed. Null: no puff this time.</returns>
    internal InkPoint? Skin(Vector2 spot, int without) {
        var now = Environment.TickCount64;
        if(now - puffed < SkinEvery || !skin.Hit(spot, without, out var hit) || !InkSkin.Rest(hit, out var at, out var normal)) return null;
        puffed = now;
        for(var i = 0; i < offsets.Length; i++) offsets[i] = Scattered(i < Patches ? 0.42f : 0.55f);
        InkSkinPrint.Drop(hit.Mesh!, at, normal, hit.Side, offsets, found);
        for(var i = 0; i < offsets.Length; i++) {
            var soft = i < Patches;
            if(found[i].Tri < 0 || !skin.Point(new SurfaceHit(hit.Mesh, found[i].Tri, found[i].Bary, hit.Side), style.Dye, soft ? style.SprayReach * 0.65f : Grain, out var point)) continue;
            var strength = soft ? Soft : 0.2f + 0.45f * random.NextSingle();
            book.Add(point with { Opacity = strength * style.Opacity, Soft = soft }, false);
        }
        return skin.Point(hit, style.Dye, Grain, out var middle) ? middle : null;
    }

    // (thick near the middle, thinning out: a bell round it, cut off a little past its reach)
    private Vector2 Scattered(float spread) {
        var far = MathF.Min(1.3f, spread * MathF.Sqrt(-2 * MathF.Log(1 - random.NextSingle())));
        var (sin, cos) = MathF.SinCos(random.NextSingle() * MathF.Tau);
        return new Vector2(cos, sin) * far * style.SprayReach;
    }
}
