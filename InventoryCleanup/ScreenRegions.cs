using System.Collections.Generic;
using System.Numerics;

namespace InventoryCleanup;

public readonly record struct ScreenRect(Vector2 Min, Vector2 Max)
{
    public bool IsEmpty => Max.X <= Min.X || Max.Y <= Min.Y;

    public bool Overlaps(ScreenRect other) =>
        Min.X < other.Max.X && other.Min.X < Max.X && Min.Y < other.Max.Y && other.Min.Y < Max.Y;
}

/// <summary>
/// The highlights are drawn by Dalamud on top of the whole game UI, so they can't really go behind a
/// tooltip. Instead, the screen is cut into rectangles that leave out every tooltip/menu, and highlights
/// are only drawn inside those, which looks the same as being underneath.
/// </summary>
public static class ScreenRegions
{
    /// <summary>The parts of <paramref name="area"/> not covered by any of <paramref name="holes"/>.</summary>
    public static List<ScreenRect> Visible(ScreenRect area, IEnumerable<ScreenRect> holes)
    {
        var pieces = new List<ScreenRect> { area };
        foreach (var hole in holes)
        {
            if (hole.IsEmpty)
                continue;

            var next = new List<ScreenRect>();
            foreach (var piece in pieces)
                Subtract(piece, hole, next);
            pieces = next;
        }

        return pieces;
    }

    /// <summary>Adds up to four rectangles: the parts of <paramref name="piece"/> above, below, left and right of the hole.</summary>
    private static void Subtract(ScreenRect piece, ScreenRect hole, List<ScreenRect> into)
    {
        if (!piece.Overlaps(hole))
        {
            into.Add(piece);
            return;
        }

        var top = Vector2.Max(piece.Min, new Vector2(piece.Min.X, hole.Min.Y));
        var bottom = Vector2.Min(piece.Max, new Vector2(piece.Max.X, hole.Max.Y));

        AddIfNotEmpty(into, new ScreenRect(piece.Min, new Vector2(piece.Max.X, hole.Min.Y)));
        AddIfNotEmpty(into, new ScreenRect(new Vector2(piece.Min.X, hole.Max.Y), piece.Max));
        AddIfNotEmpty(into, new ScreenRect(new Vector2(piece.Min.X, top.Y), new Vector2(hole.Min.X, bottom.Y)));
        AddIfNotEmpty(into, new ScreenRect(new Vector2(hole.Max.X, top.Y), new Vector2(piece.Max.X, bottom.Y)));
    }

    private static void AddIfNotEmpty(List<ScreenRect> into, ScreenRect rect)
    {
        if (!rect.IsEmpty)
            into.Add(rect);
    }
}
