using System;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>What the marker draws with: its colour, its width, how soft and how see-through, and whether it rubs out.</summary>
internal sealed class InkStyle {
    internal Vector3 Colour { get; private set; } = new(0.95f, 0.05f, 0.35f);
    internal float Millimetres { get; private set; } = 6f;
    /// <summary>How much of the width fades out, 0 to 1. (On things only, as are the next two.)</summary>
    internal float Softness { get; private set; }
    internal float Opacity { get; private set; } = 1f;
    internal bool Erasing { get; private set; }

    /// <summary>Draws on things only, you faded and passed through.</summary>
    internal bool PastYou { get; private set; }

    internal void Pass(bool past) => PastYou = past;
    internal void Paint(Vector3 colour) => Colour = colour;
    internal void Widen(float millimetres) => Millimetres = millimetres;
    internal void Soften(float softness) => Softness = softness;
    internal void Thin(float opacity) => Opacity = opacity;
    internal void Rub(bool erasing) => Erasing = erasing;

    /// <summary>The colour as a dot keeps it: red in the low byte.</summary>
    internal uint Packed => Part(Colour.X) | Part(Colour.Y) << 8 | Part(Colour.Z) << 16;
    /// <summary>Half the width, m.</summary>
    internal float Half => Millimetres * 0.0005f;

    private static uint Part(float share) => (uint)(Math.Clamp(share, 0f, 1f) * 255f + 0.5f);
}
