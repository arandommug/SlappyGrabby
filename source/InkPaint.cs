using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>A square of paint where it lies in the world, as it is just now.</summary>
internal readonly record struct InkPlate((int Wall, int X, int Y) Key, Vector3 Corner, Vector3 Right, Vector3 Up, Vector3 Normal, InkTileImage Image);

/// <summary>The paint on the walls and things round you, stroke by stroke.</summary>
internal sealed class InkPaint {
    private const int TilesMost = 512;   // (about 19 square metres of paint: two thirds of a megabyte each)
    private const int UndoMost = 256;    // (squares kept as they were: strokes are forgotten oldest first past that)

    // (a square as a stroke found it; After: as the stroke left it, kept once the stroke's taken back)
    private sealed record Change(InkWall Wall, (int, int) At, InkTile Tile, byte[] Before, bool Made, byte[]? After = null);

    private readonly List<InkWall> walls = new();
    private readonly List<List<Change>> done = new();
    private readonly Stack<List<Change>> undone = new();
    private readonly Random random = new();
    private InkWall? current;
    private Vector3 last;
    private int stroke, tiles, kept, walled, changes, made = -1;
    private bool open;
    private InkPlate[] plates = [];

    internal bool Full => tiles >= TilesMost;
    internal bool Empty => tiles == 0;

    /// <summary>The wall last painted on. Null: none.</summary>
    internal InkWall? Latest { get; private set; }

    /// <summary>A new stroke: what's painted from here on is taken back together.</summary>
    internal void Begin() {
        End();
        stroke++;
        current = null;
    }

    /// <summary>What was taken back is let go of: something else has been drawn.</summary>
    internal void ForgetUndone() => undone.Clear();

    /// <summary>The brush at a spot of a thing; <paramref name="join"/>: drawn there from the spot before. An eraser takes off
    /// all that shows there, whichever wall it's on.</summary>
    /// <returns>Anything was painted or there to take off.</returns>
    internal bool Paint(Vector3 at, Vector3 normal, InkStyle style, bool join) {
        var dab = new InkDab(style.Dye, MathF.Max(1, style.Half / InkWall.Dot), style.Softness, style.Opacity, style.Erasing);
        var from = join ? last : at;
        last = at;
        if(dab.Erase) {
            var any = false;
            foreach(var wall in walls)
                if(wall.Shows(at)) any |= Lay(wall, wall.Shows(from) ? from : at, at, dab);
            return any;
        }
        if(WallAt(at, normal) is not { } on) return false;
        return Lay(on, on.Shows(from) ? from : at, at, dab);
    }

    /// <summary>A puff of spray at a spot of a thing, <paramref name="radius"/> metres round it.</summary>
    internal bool Spray(Vector3 at, Vector3 normal, float radius, float flow, uint colour) {
        if(WallAt(at, normal) is not { } wall) return false;
        var middle = wall.On(at);
        var reach = radius / InkWall.Dot;
        var least = (middle - new Vector2(reach)) / InkTile.Side;
        var most = (middle + new Vector2(reach)) / InkTile.Side;
        var any = false;
        for(var y = (int)MathF.Floor(least.Y); y <= (int)MathF.Floor(most.Y); y++)
            for(var x = (int)MathF.Floor(least.X); x <= (int)MathF.Floor(most.X); x++) {
                if(Square(wall, (x, y), false) is not { } tile) continue;
                InkBrush.Spray(tile, middle - new Vector2(x, y) * InkTile.Side, reach, flow, colour, random);
                any = true;
            }
        if(any) (changes, Latest) = (changes + 1, wall);
        return any;
    }

    // (the wall the spot is part of, made if it's a new one. Null: no room for one)
    private InkWall? WallAt(Vector3 at, Vector3 normal) {
        if(current == null || !current.Takes(at, normal)) current = walls.Find(wall => wall.Takes(at, normal));
        if(current == null && !Full) walls.Add(current = new(++walled, at, normal));
        return current;
    }

    /// <summary>A picture put down on a thing, its middle at the spot, <paramref name="wide"/> metres across, its top towards
    /// <paramref name="up"/> (a direction in the world).</summary>
    internal bool Paste(Vector3 at, Vector3 normal, Vector3 up, InkImage image, float wide, float opacity, bool glows = false) {
        if(WallAt(at, normal) is not { } wall) return false;
        var flat = new Vector2(Vector3.Dot(up, wall.Right), Vector3.Dot(up, wall.Up));
        flat = flat.LengthSquared() > 1e-8f ? Vector2.Normalize(flat) : Vector2.UnitY;
        var size = new Vector2(wide, wide * image.Height / image.Width) / InkWall.Dot;
        var spot = new InkSpot(wall.On(at), new(flat.Y, -flat.X), flat, size, opacity);
        var reach = new Vector2(size.Length() / 2 + 1);
        var picture = image.Shrunk((int)(MathF.Max(size.X, size.Y) * 2));
        var least = (spot.Centre - reach) / InkTile.Side;
        var most = (spot.Centre + reach) / InkTile.Side;
        var any = false;
        for(var y = (int)MathF.Floor(least.Y); y <= (int)MathF.Floor(most.Y); y++)
            for(var x = (int)MathF.Floor(least.X); x <= (int)MathF.Floor(most.X); x++) {
                var corner = new Vector2(x, y) * InkTile.Side;
                // (a square the turned picture only comes near gets no paint and needn't be)
                if(!InkBrush.Reaches(spot, corner, picture) || Square(wall, (x, y), false) is not { } tile) continue;
                InkBrush.Press(tile, corner, spot, picture, glows);
                any = true;
            }
        if(any) (changes, Latest) = (changes + 1, wall);
        return any;
    }

    private bool Lay(InkWall wall, Vector3 from, Vector3 to, in InkDab dab) {
        Vector2 a = wall.On(from), b = wall.On(to);
        var reach = new Vector2(dab.Radius + 1);
        var least = (Vector2.Min(a, b) - reach) / InkTile.Side;
        var most = (Vector2.Max(a, b) + reach) / InkTile.Side;
        var any = false;
        for(var y = (int)MathF.Floor(least.Y); y <= (int)MathF.Floor(most.Y); y++)
            for(var x = (int)MathF.Floor(least.X); x <= (int)MathF.Floor(most.X); x++) {
                if(Square(wall, (x, y), dab.Erase) is not { } tile) continue;
                var corner = new Vector2(x, y) * InkTile.Side;
                InkBrush.Line(tile, a - corner, b - corner, dab);
                any = true;
            }
        if(any) changes++;
        if(any && !dab.Erase) Latest = wall;
        return any;
    }

    // (a wall's square, made if it's new and there's room - an eraser makes none: nothing to take off where nothing was put -
    // and kept as it was, for this stroke to be taken back)
    private InkTile? Square(InkWall wall, (int, int) at, bool erasing) {
        var fresh = false;
        if(!wall.Tiles.TryGetValue(at, out var tile)) {
            if(erasing || Full) return null;
            wall.Tiles[at] = tile = new();
            tiles++;
            fresh = true;
        }
        Hold(wall, at, tile, fresh);
        return tile;
    }

    // (the first the stroke comes to a square: it's kept as it was, to paint over and to go back to)
    private void Hold(InkWall wall, (int, int) at, InkTile tile, bool fresh) {
        if(open && tile.HeldBy(stroke)) return;
        if(!open) {
            done.Add(new());
            open = true;
        }
        done[^1].Add(new(wall, at, tile, tile.Hold(stroke), fresh));
        kept++;
        while(kept > UndoMost && done.Count > 1) {
            kept -= done[0].Count;
            done.RemoveAt(0);
        }
    }

    private void End() {
        if(!open) return;
        foreach(var change in done[^1]) change.Tile.Rest();
        open = false;
    }

    /// <summary>The last stroke taken back.</summary>
    internal void Undo() {
        End();
        if(done.Count == 0) return;
        var back = new List<Change>(done[^1].Count);
        foreach(var change in done[^1]) {
            back.Add(change with { After = (byte[])change.Tile.Paint.Clone() });
            change.Tile.Restore(change.Before);
            // (a square that stroke made: gone again)
            if(change.Made && change.Wall.Tiles.Remove(change.At)) tiles--;
        }
        undone.Push(back);
        kept -= done[^1].Count;
        done.RemoveAt(done.Count - 1);
        current = null;
        changes++;
    }

    /// <summary>The stroke last taken back, done again.</summary>
    internal void Redo() {
        End();
        if(!undone.TryPop(out var again)) return;
        foreach(var change in again) {
            if(change.Made && !change.Wall.Tiles.ContainsKey(change.At)) {
                change.Wall.Tiles[change.At] = change.Tile;
                tiles++;
            }
            change.Tile.Restore(change.After!);
            Latest = change.Wall;
        }
        done.Add(again);
        kept += again.Count;
        current = null;
        changes++;
    }

    internal void Clear() {
        undone.Clear();
        if(walls.Count == 0) return;
        walls.Clear();
        done.Clear();
        current = Latest = null;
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
