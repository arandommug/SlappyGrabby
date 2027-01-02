using System;
using System.Numerics;
using Dalamud.Interface;

namespace GrabbySlappy;

/// <summary>What the marker does with a press of the button.</summary>
internal enum InkTool { Brush, Spray, Eraser, Line, Box, Circle, Arrow, Stamp }

/// <summary>What the marker draws with: its tool, its colour, its width, how soft and how see-through, and which stamp.</summary>
internal sealed class InkStyle {
    internal const float SmallestStamp = 0.02f, LargestStamp = 0.6f;   // (m)
    internal const float Narrowest = 2f, Widest = 100f;                // (mm, a line's)
    private const float SprayNarrowest = 6f, SprayWidest = 48f;        // (mm: outside these the spray goes no smaller or bigger)
    internal const uint Neon = 1u << 24;                               // (in a dot's colour: it glows)

    internal InkTool Tool { get; private set; }
    internal Vector3 Colour { get; private set; } = new(0.95f, 0.05f, 0.35f);
    internal float Millimetres { get; private set; } = 6f;
    /// <summary>How much of the width fades out, 0 to 1. (On things only, as is the next.)</summary>
    internal float Softness { get; private set; }
    internal float Opacity { get; private set; } = 1f;

    /// <summary>The stamp in hand (its id on the shelf), how wide it's put down (m) and how far it's turned (degrees).</summary>
    internal string Stamp { get; private set; } = "heart";
    internal float StampWide { get; private set; } = 0.1f;
    internal float StampTurn { get; private set; }

    /// <summary>Draws on things only, you faded and passed through.</summary>
    internal bool PastYou { get; private set; }

    /// <summary>Your arm and back go where you draw, the marker in your hand. Off: you stay as you are.</summary>
    internal bool Moves { get; private set; } = true;

    /// <summary>The ink glows: its colour whatever the light. Off: dark where what it's on is dark.</summary>
    internal bool Glows { get; private set; }

    internal bool Erasing => Tool == InkTool.Eraser;
    /// <summary>The button dragged from end to end, and the shape drawn when it's let go.</summary>
    internal bool Shaping => Tool is InkTool.Line or InkTool.Box or InkTool.Circle or InkTool.Arrow;

    internal void Use(InkTool tool) => Tool = tool;
    internal void Pass(bool past) => PastYou = past;
    internal void Move(bool moves) => Moves = moves;
    internal void Glow(bool glows) => Glows = glows;
    internal void Paint(Vector3 colour) => Colour = colour;
    internal void Widen(float millimetres) => Millimetres = Math.Clamp(millimetres, Narrowest, Widest);
    internal void Soften(float softness) => Softness = softness;
    internal void Thin(float opacity) => Opacity = opacity;
    internal void Size(float wide) => StampWide = Math.Clamp(wide, SmallestStamp, LargestStamp);
    internal void Turn(float degrees) => StampTurn = degrees;

    /// <summary>A stamp picked: the button puts it down from here on.</summary>
    internal void Take(string stamp) {
        Stamp = stamp;
        Tool = InkTool.Stamp;
    }

    /// <summary>The colour as a dot keeps it: red in the low byte.</summary>
    internal uint Packed => Part(Colour.X) | Part(Colour.Y) << 8 | Part(Colour.Z) << 16;
    /// <summary>What's laid down: the colour, and whether it glows.</summary>
    internal uint Dye => Packed | (Glows ? Neon : 0);
    /// <summary>Half the width, m.</summary>
    internal float Half => Millimetres * 0.0005f;
    /// <summary>How far round the spot the spray goes, m.</summary>
    internal float SprayReach => Math.Clamp(Millimetres, SprayNarrowest, SprayWidest) * 0.0025f;
    /// <summary>How far round the spot the tool in hand draws, m. (A stamp's size is its own.)</summary>
    internal float Reach => Tool == InkTool.Spray ? SprayReach : Half;

    /// <summary>How wide the tool in hand is set: m for a stamp, else mm.</summary>
    internal float ToolWide => Tool switch {
        InkTool.Stamp => StampWide,
        InkTool.Spray => Math.Clamp(Millimetres, SprayNarrowest, SprayWidest),
        _ => Millimetres,
    };

    /// <summary>The tool in hand made that wide, as <see cref="ToolWide"/> gives it.</summary>
    internal void Resize(float wide) {
        if(Tool == InkTool.Stamp) Size(wide);
        else Widen(Tool == InkTool.Spray ? Math.Clamp(wide, SprayNarrowest, SprayWidest) : wide);
    }

    internal static FontAwesomeIcon IconOf(InkTool tool) => tool switch {
        InkTool.Spray => FontAwesomeIcon.SprayCan,
        InkTool.Eraser => FontAwesomeIcon.Eraser,
        InkTool.Stamp => FontAwesomeIcon.Stamp,
        InkTool.Line => FontAwesomeIcon.Slash,
        InkTool.Box => FontAwesomeIcon.VectorSquare,
        InkTool.Circle => FontAwesomeIcon.Circle,
        InkTool.Arrow => FontAwesomeIcon.ArrowRight,
        _ => FontAwesomeIcon.PaintBrush,
    };

    private static uint Part(float share) => (uint)(Math.Clamp(share, 0f, 1f) * 255f + 0.5f);
}
