using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>A shape on its way: being dragged out on the screen, then the spots of it the pen has still to draw.</summary>
internal sealed class InkTrace {
    private readonly Queue<Vector2> left = new();

    /// <summary>Where the shape being dragged out began. Null: none is.</summary>
    internal Vector2? From { get; private set; }
    /// <summary>Spots of it are still to be drawn.</summary>
    internal bool Going => left.Count > 0;

    internal void Drag(Vector2 from) {
        left.Clear();
        From = from;
    }

    /// <summary>The button let go: the shape from where it began to there is to be drawn.</summary>
    internal void Release(InkTool tool, Vector2 to) {
        if(From is { } from)
            foreach(var spot in InkShapes.Way(tool, from, to)) left.Enqueue(spot);
        From = null;
    }

    internal bool Next(out Vector2 spot) => left.TryDequeue(out spot);

    internal void Stop() {
        left.Clear();
        From = null;
    }
}
