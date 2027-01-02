using System;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>Puts the stamp in hand down, upright as you look at it and turned as set: pressed into the paint on a thing, or
/// printed onto your skin in dots.</summary>
internal sealed class InkStamper(InkBook book, InkStyle style, InkStampShelf shelf, InkSkin skin) {
    private const float Above = 24f;   // (pixels: the spot looked at to tell which way up is)

    /// <summary>Null: the stamp in hand can be put down.</summary>
    internal string? Waiting => shelf.Image(style.Stamp, style.Packed) == null ? "the stamp isn't ready" : null;

    /// <param name="spot">Where on the screen it was pressed.</param>
    internal void OnThing(Vector3 at, Vector3 normal, Vector2 spot) {
        if(shelf.Image(style.Stamp, style.Packed) is not { } image) return;
        var up = Vector3.UnitY;
        if(CameraPosition(out var camera) && LeanPicker.MouseRay(spot - new Vector2(0, Above), out _, out var way) && MathF.Abs(Vector3.Dot(way, normal)) > 0.05f) {
            var higher = camera + way * (Vector3.Dot(at - camera, normal) / Vector3.Dot(way, normal));
            if(Vector3.DistanceSquared(higher, at) < 1) up = higher - at;
        }
        book.Paste(at, normal, Turned(up, normal), image, style.StampWide, style.Opacity, style.Glows);
    }

    internal void OnSkin(Vector2 spot) {
        if(shelf.Image(style.Stamp, style.Packed) is not { } image || !skin.Hit(spot, 0, out var hit) || !InkSkin.Rest(hit, out var at, out var normal)) return;
        // (which way up is on you: where the skin a little higher on the screen lies at rest; off your edge, as you stand)
        var up = Vector3.UnitY;
        if(skin.Hit(spot - new Vector2(0, Above), 0, out var above) && InkSkin.Rest(above, out var higher, out _) && Vector3.DistanceSquared(higher, at) is > 1e-8f and < 0.02f) up = higher - at;
        up -= normal * Vector3.Dot(up, normal);
        if(up.LengthSquared() < 1e-8f) up = -Vector3.UnitZ;
        var (specks, half) = InkSkinPrint.Print(hit.Mesh!, at, normal, Turned(Vector3.Normalize(up), normal), hit.Side, image, style.StampWide);
        foreach(var speck in specks) {
            if(book.Skin.Full) break;
            if(skin.Point(new SurfaceHit(hit.Mesh, speck.Tri, speck.Bary, hit.Side), speck.Colour | (style.Glows ? InkStyle.Neon : 0), half, out var point)) book.Add(point, false);
        }
    }

    // (clockwise as you look at it)
    private Vector3 Turned(Vector3 up, Vector3 normal) => Vector3.Transform(up, Quaternion.CreateFromAxisAngle(normal, -style.StampTurn * MathF.PI / 180));
}
