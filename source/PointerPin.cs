using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace GrabbySlappy;

/// <summary>The mouse's pointer held where it is on the desktop, for a drag that only wants to know how far the mouse goes.</summary>
internal static class PointerPin {
    [StructLayout(LayoutKind.Sequential)]
    private struct Spot {
        public int X, Y;
    }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Spot at);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);

    /// <summary>Holds it where it is now. Each call of what's returned says how far it was moved since the last (pixels) and
    /// puts it back; with another program in front it's left alone.</summary>
    internal static Func<Vector2> Hold() {
        if(!GetCursorPos(out var at)) return static () => default;
        return () => {
            if(!Keys.GameInFront() || !GetCursorPos(out var now) || now.X == at.X && now.Y == at.Y) return default;
            SetCursorPos(at.X, at.Y);
            return new Vector2(now.X - at.X, now.Y - at.Y);
        };
    }
}
