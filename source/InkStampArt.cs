using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>The stamps that come with the marker, as outlines: loops of points in a square from -0.5 to 0.5, up being up. A place
/// is inside a stamp when an odd number of its loops go round it, so a loop in a loop is a hole.</summary>
internal static class InkStampArt {
    internal static readonly string[] Ids = { "heart", "star", "kiss", "paw", "smile", "bolt", "moon", "flower" };

    private const int Side = 256;

    internal static Vector2[][] Loops(string id) => id switch {
        "heart" => [Curve(64, t => new Vector2(16 * MathF.Pow(MathF.Sin(t), 3), 13 * MathF.Cos(t) - 5 * MathF.Cos(2 * t) - 2 * MathF.Cos(3 * t) - MathF.Cos(4 * t) + 2.5f) / 34f)],
        "star" => [Curve(10, t => new Vector2(MathF.Sin(t), MathF.Cos(t)) * ((int)MathF.Round(t / (MathF.Tau / 10)) % 2 == 0 ? 0.5f : 0.21f))],
        "kiss" => [
            [new(-.48f, .02f), new(-.34f, .12f), new(-.2f, .23f), new(-.11f, .24f), new(0, .17f), new(.11f, .24f), new(.2f, .23f), new(.34f, .12f), new(.48f, .02f), new(.24f, .04f), new(0, .02f), new(-.24f, .04f)],
            [new(-.44f, -.03f), new(-.2f, -.03f), new(0, -.05f), new(.2f, -.03f), new(.44f, -.03f), new(.3f, -.16f), new(.14f, -.25f), new(0, -.27f), new(-.14f, -.25f), new(-.3f, -.16f)],
        ],
        "paw" => [Oval(-.34f, .04f, .095f, .13f), Oval(-.13f, .27f, .1f, .14f), Oval(.13f, .27f, .1f, .14f), Oval(.34f, .04f, .095f, .13f), Oval(0, -.2f, .24f, .2f)],
        "smile" => [
            Oval(0, 0, .49f, .49f), Oval(0, 0, .42f, .42f), Oval(-.15f, .12f, .055f, .085f), Oval(.15f, .12f, .055f, .085f),
            [new(-.26f, -.08f), new(-.14f, -.14f), new(0, -.16f), new(.14f, -.14f), new(.26f, -.08f), new(.18f, -.21f), new(0, -.27f), new(-.18f, -.21f)],
        ],
        "bolt" => [[new(.08f, .5f), new(-.26f, -.04f), new(-.02f, -.04f), new(-.12f, -.5f), new(.27f, .1f), new(.02f, .1f), new(.22f, .5f)]],
        "moon" => [Crescent()],
        "flower" => [Curve(80, t => new Vector2(MathF.Sin(t), MathF.Cos(t)) * (0.28f + 0.21f * MathF.Abs(MathF.Cos(2.5f * t)))), Oval(0, 0, .11f, .11f)],
        _ => [],
    };

    private static Vector2[] Curve(int points, Func<float, Vector2> at) {
        var loop = new Vector2[points];
        for(var i = 0; i < points; i++) loop[i] = at(i * MathF.Tau / points);
        return loop;
    }

    private static Vector2[] Oval(float x, float y, float wide, float high) => Curve(48, t => new Vector2(x + wide * MathF.Cos(t), y + high * MathF.Sin(t)));

    // (the outer round of one circle, and back along another that bites into it)
    private static Vector2[] Crescent() {
        var loop = new List<Vector2>();
        for(var i = 0; i <= 32; i++) {
            var t = MathF.PI * (0.38f + 1.42f * i / 32);
            loop.Add(new(0.46f * MathF.Cos(t), 0.46f * MathF.Sin(t)));
        }
        Vector2 end = loop[^1], start = loop[0], outward = Vector2.Normalize(new Vector2(-(end - start).Y, (end - start).X));
        if(outward.X > 0) outward = -outward;
        for(var i = 1; i < 24; i++) {
            var t = i / 24f;
            loop.Add(Vector2.Lerp(end, start, t) + outward * MathF.Sin(t * MathF.PI) * 0.2f);
        }
        return loop.ToArray();
    }

    /// <summary>A stamp filled in one colour (red in the low byte), its edges smoothed.</summary>
    internal static InkImage Render(string id, uint colour) {
        var loops = Loops(id);
        var image = new InkImage(Side, Side);
        var crossings = new List<float>();
        var covered = new int[Side];
        // (four lines through each row of dots, and four places across each)
        for(var y = 0; y < Side; y++) {
            Array.Clear(covered);
            for(var line = 0; line < 4; line++) {
                var at = 0.5f - (y + (line + 0.5f) / 4) / Side;
                crossings.Clear();
                foreach(var loop in loops)
                    for(int i = 0, j = loop.Length - 1; i < loop.Length; j = i++)
                        if(loop[i].Y > at != loop[j].Y > at)
                            crossings.Add((loop[j].X + (at - loop[j].Y) / (loop[i].Y - loop[j].Y) * (loop[i].X - loop[j].X) + 0.5f) * Side);
                crossings.Sort();
                for(var i = 0; i + 1 < crossings.Count; i += 2)
                    for(var s = Math.Max(0, (int)MathF.Ceiling(crossings[i] * 4 - 0.5f)); s < Math.Min(Side * 4, crossings[i + 1] * 4 - 0.5f); s++) covered[s / 4]++;
            }
            for(var x = 0; x < Side; x++) {
                if(covered[x] == 0) continue;
                var share = covered[x] / 16f;
                var i = (y * Side + x) * 4;
                for(var k = 0; k < 3; k++) image.Pixels[i + k] = (byte)((colour >> (k * 8) & 255) * share + 0.5f);
                image.Pixels[i + 3] = (byte)(255 * share + 0.5f);
            }
        }
        return image;
    }
}
