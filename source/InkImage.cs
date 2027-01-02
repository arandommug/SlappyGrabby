using System;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>A small picture with see-through parts: premultiplied red, green, blue, alpha, a byte each, the top row first. What a
/// stamp is, and what a drawing becomes to be saved.</summary>
internal sealed class InkImage(int width, int height, byte[] pixels) {
    internal InkImage(int width, int height) : this(width, height, new byte[width * height * 4]) { }

    internal int Width { get; } = width;
    internal int Height { get; } = height;
    internal byte[] Pixels { get; } = pixels;

    /// <summary>The colour at a place in it (0 to 1 from the top left), blended from the four dots round it; premultiplied, 0 to 255.</summary>
    internal Vector4 Sample(float u, float v) {
        float x = Math.Clamp(u * Width - 0.5f, 0, Width - 1), y = Math.Clamp(v * Height - 0.5f, 0, Height - 1);
        int x0 = (int)x, y0 = (int)y, x1 = Math.Min(x0 + 1, Width - 1), y1 = Math.Min(y0 + 1, Height - 1);
        float across = x - x0, down = y - y0;
        var top = Vector4.Lerp(At(x0, y0), At(x1, y0), across);
        return Vector4.Lerp(top, Vector4.Lerp(At(x0, y1), At(x1, y1), across), down);
    }

    private Vector4 At(int x, int y) {
        var i = (y * Width + x) * 4;
        return new(Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]);
    }

    /// <summary>This picture, or one halved again and again till its longer side is no more than <paramref name="most"/>: a big
    /// one read dot by dot would come out speckled.</summary>
    internal InkImage Shrunk(int most) {
        var image = this;
        while(Math.Max(image.Width, image.Height) > Math.Max(1, most)) image = image.Halved();
        return image;
    }

    private InkImage Halved() {
        var half = new InkImage(Math.Max(1, Width / 2), Math.Max(1, Height / 2));
        for(var y = 0; y < half.Height; y++)
            for(var x = 0; x < half.Width; x++) {
                int x0 = Math.Min(x * 2, Width - 1), x1 = Math.Min(x0 + 1, Width - 1), y0 = Math.Min(y * 2, Height - 1), y1 = Math.Min(y0 + 1, Height - 1);
                for(var k = 0; k < 4; k++)
                    half.Pixels[(y * half.Width + x) * 4 + k] = (byte)((Pixels[(y0 * Width + x0) * 4 + k] + Pixels[(y0 * Width + x1) * 4 + k] +
                        Pixels[(y1 * Width + x0) * 4 + k] + Pixels[(y1 * Width + x1) * 4 + k] + 2) / 4);
            }
        return half;
    }

    /// <summary>A round-ended line over what's there. Points and <paramref name="half"/> (its half width) in dots.
    /// <paramref name="soft"/>: fading to nothing at its edge.</summary>
    internal void Line(Vector2 from, Vector2 to, float half, uint colour, float opacity = 1f, bool soft = false) {
        var reach = new Vector2(half + 1);
        var least = Vector2.Min(from, to) - reach;
        var most = Vector2.Max(from, to) + reach;
        var along = to - from;
        var length = along.LengthSquared();
        for(var y = Math.Max(0, (int)least.Y); y <= Math.Min(Height - 1, (int)most.Y); y++)
            for(var x = Math.Max(0, (int)least.X); x <= Math.Min(Width - 1, (int)most.X); x++) {
                var at = new Vector2(x + 0.5f, y + 0.5f) - from;
                var t = length > 0 ? Math.Clamp(Vector2.Dot(at, along) / length, 0, 1) : 0;
                var far = (at - along * t).Length();
                var share = opacity * Math.Clamp(soft ? 1 - far / half : half + 0.5f - far, 0, 1);
                if(share <= 0) continue;
                var i = (y * Width + x) * 4;
                var keep = 1 - share;
                for(var k = 0; k < 3; k++) Pixels[i + k] = (byte)((colour >> (k * 8) & 255) * share + Pixels[i + k] * keep + 0.5f);
                Pixels[i + 3] = (byte)(255 * share + Pixels[i + 3] * keep + 0.5f);
            }
    }

    /// <summary>Cut down to what isn't clear. Null: all of it is.</summary>
    internal InkImage? Trimmed() {
        int x0 = Width, y0 = Height, x1 = -1, y1 = -1;
        for(var y = 0; y < Height; y++)
            for(var x = 0; x < Width; x++) {
                if(Pixels[(y * Width + x) * 4 + 3] == 0) continue;
                (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
            }
        if(x1 < 0) return null;
        var cut = new InkImage(x1 - x0 + 1, y1 - y0 + 1);
        for(var y = 0; y < cut.Height; y++) Array.Copy(Pixels, ((y0 + y) * Width + x0) * 4, cut.Pixels, y * cut.Width * 4, cut.Width * 4);
        return cut;
    }

    /// <summary>As a PNG keeps it: the colours not multiplied by the alpha.</summary>
    internal byte[] Straight() {
        var bytes = (byte[])Pixels.Clone();
        for(var i = 0; i < bytes.Length; i += 4) {
            int alpha = bytes[i + 3];
            if(alpha is 0 or 255) continue;
            for(var k = 0; k < 3; k++) bytes[i + k] = (byte)Math.Min(255, (bytes[i + k] * 255 + alpha / 2) / alpha);
        }
        return bytes;
    }

    /// <summary>From colours not multiplied by the alpha, rows <paramref name="pitch"/> bytes apart.</summary>
    internal static InkImage FromStraight(byte[] bytes, int width, int height, int pitch) {
        var image = new InkImage(width, height);
        for(var y = 0; y < height; y++)
            for(var x = 0; x < width; x++) {
                int from = y * pitch + x * 4, to = (y * width + x) * 4, alpha = bytes[from + 3];
                for(var k = 0; k < 3; k++) image.Pixels[to + k] = (byte)((bytes[from + k] * alpha + 127) / 255);
                image.Pixels[to + 3] = (byte)alpha;
            }
        return image;
    }
}
