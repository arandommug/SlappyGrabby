using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>A square of paint where it lies in the world, as it is just now.</summary>
internal readonly record struct InkPlate((int Wall, int X, int Y) Key, Vector3 Corner, Vector3 Right, Vector3 Up, Vector3 Normal, InkTileImage Image);

/// <summary>The paint on the walls and things round you, stroke by stroke.</summary>
internal sealed class InkPaint {
    private const int TilesMost = 512;   // (about 19 square metres of paint: half a megabyte each)
    private const int UndoMost = 256;    // (squares kept as they were: strokes are forgotten oldest first past that)

    private readonly List<InkWall> walls = new();
    private readonly List<List<(InkWall Wall, (int, int) At, InkTile Tile, byte[] Before, bool Made)>> done = new();
    private InkWall? current;
    private Vector3 last;
    private int stroke, tiles, kept, walled, changes, made = -1;
    private bool open;
    private InkPlate[] plates = [];

    internal bool Full => tiles >= TilesMost;
    internal bool Empty => tiles == 0;

    /// <summary>A new stroke: what's painted from here on is taken back together.</summary>
    internal void Begin() {
        End();
        stroke++;
        current = null;
    }

    /// <summary>The brush at a spot of a thing; <paramref name="join"/>: drawn there from the spot before. An eraser takes off
    /// all that shows there, whichever wall it's on.</summary>
    /// <returns>Anything was painted or there to take off.</returns>
    internal bool Paint(Vector3 at, Vector3 normal, InkStyle style, bool join) {
        var dab = new InkDab(style.Packed, MathF.Max(1, style.Half / InkWall.Dot), style.Softness, style.Opacity, style.Erasing);
        var from = join ? last : at;
        last = at;
        if(dab.Erase) {
            var any = false;
            foreach(var wall in walls)
                if(wall.Shows(at)) any |= Lay(wall, wall.Shows(from) ? from : at, at, dab);
            return any;
        }
        if(current == null || !current.Takes(at, normal)) current = walls.Find(wall => wall.Takes(at, normal));
        if(current == null) {
            if(Full) return false;
            walls.Add(current = new(++walled, at, normal));
        }
        return Lay(current, current.Shows(from) ? from : at, at, dab);
    }

    private bool Lay(InkWall wall, Vector3 from, Vector3 to, in InkDab dab) {
        Vector2 a = wall.On(from), b = wall.On(to);
        var reach = new Vector2(dab.Radius + 1);
        var least = (Vector2.Min(a, b) - reach) / InkTile.Side;
        var most = (Vector2.Max(a, b) + reach) / InkTile.Side;
        var any = false;
        for(var y = (int)MathF.Floor(least.Y); y <= (int)MathF.Floor(most.Y); y++)
            for(var x = (int)MathF.Floor(least.X); x <= (int)MathF.Floor(most.X); x++) {
                var made = false;
                if(!wall.Tiles.TryGetValue((x, y), out var tile)) {
                    // (nothing to take off where nothing was put)
                    if(dab.Erase || Full) continue;
                    wall.Tiles[(x, y)] = tile = new();
                    tiles++;
                    made = true;
                }
                Hold(wall, (x, y), tile, made);
                var corner = new Vector2(x, y) * InkTile.Side;
                InkBrush.Line(tile, a - corner, b - corner, dab);
                any = true;
            }
        if(any) changes++;
        return any;
    }

    // (the first the stroke comes to a square: it's kept as it was, to paint over and to go back to)
    private void Hold(InkWall wall, (int, int) at, InkTile tile, bool made) {
        if(open && tile.HeldBy(stroke)) return;
        if(!open) {
            done.Add(new());
            open = true;
        }
        done[^1].Add((wall, at, tile, tile.Hold(stroke), made));
        kept++;
        while(kept > UndoMost && done.Count > 1) {
            kept -= done[0].Count;
            done.RemoveAt(0);
        }
    }

    private void End() {
        if(!open) return;
        foreach(var (_, _, tile, _, _) in done[^1]) tile.Rest();
        open = false;
    }

    /// <summary>The last stroke taken back.</summary>
    internal void Undo() {
        End();
        if(done.Count == 0) return;
        foreach(var (wall, at, tile, before, made) in done[^1]) {
            tile.Restore(before);
            // (a square that stroke made: gone again)
            if(made && wall.Tiles.Remove(at)) tiles--;
        }
        kept -= done[^1].Count;
        done.RemoveAt(done.Count - 1);
        current = null;
        changes++;
    }

    internal void Clear() {
        if(walls.Count == 0) return;
        walls.Clear();
        done.Clear();
        current = null;
        (tiles, kept, open) = (0, 0, false);
        changes++;
    }

    /// <summary>All the squares as they are now: the same list until something's painted.</summary>
    internal InkPlate[] Plates() {
        if(made == changes) return plates;
        var all = new InkPlate[tiles];
        var n = 0;
        foreach(var wall in walls)
            foreach(var (at, tile) in wall.Tiles)
                all[n++] = new((wall.Id, at.X, at.Y), wall.Corner(at), wall.Right, wall.Up, wall.Normal, tile.Image());
        made = changes;
        return plates = all;
    }
}
