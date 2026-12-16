using System.Collections.Generic;

namespace InventoryCleanup;

/// <summary>A flagged item at its real position: bag (0-3) and slot (0-34).</summary>
public sealed record FlaggedSlot(int Page, int Slot, uint ItemId, uint Icon, string Name, int Quantity, bool IsHq, CleanupFlag Flag);

/// <summary>
/// One guess at how the inventory window lays items out. FFXIV sorts the inventory on the client
/// (saved in ITEMODR.DAT), so what you see on page 2, slot 5 can really live in bag 4, slot 30.
/// </summary>
public sealed class DisplayLayout
{
    private readonly Dictionary<FlaggedSlot, (int Page, int Slot)> positions = new(ReferenceEqualityComparer.Instance);

    public DisplayLayout(string name, IReadOnlyList<IReadOnlyList<uint>> pageIcons, IReadOnlyDictionary<(int Page, int Slot), FlaggedSlot> bySlot)
    {
        Name = name;
        PageIcons = pageIcons;
        BySlot = bySlot;
        foreach (var (position, flagged) in bySlot)
            positions[flagged] = position;
    }

    public string Name { get; }

    /// <summary>Expected icon for each on-screen page and slot.</summary>
    public IReadOnlyList<IReadOnlyList<uint>> PageIcons { get; }

    /// <summary>Flagged items by on-screen page and slot.</summary>
    public IReadOnlyDictionary<(int Page, int Slot), FlaggedSlot> BySlot { get; }

    /// <summary>Where a flagged item shows up on screen in this layout.</summary>
    public (int Page, int Slot)? PositionOf(FlaggedSlot flagged) =>
        positions.TryGetValue(flagged, out var position) ? position : null;
}

public static class DisplayOrder
{
    /// <summary>
    /// Builds a layout. <paramref name="map"/>[n] is the real (bag, slot) shown at on-screen position n
    /// (page n / 35, slot n % 35); null entries or positions past the end show as empty.
    /// </summary>
    public static DisplayLayout Build(
        string name, IReadOnlyList<(int Page, int Slot)?> map, IReadOnlyList<IReadOnlyList<uint>> containerIcons,
        IReadOnlyDictionary<(int Page, int Slot), FlaggedSlot> containerFlags)
    {
        const int perPage = PageMatcher.SlotsPerPage;
        var pages = containerIcons.Count;
        var icons = new uint[pages][];
        var bySlot = new Dictionary<(int, int), FlaggedSlot>();

        for (var page = 0; page < pages; page++)
        {
            icons[page] = new uint[perPage];
            for (var slot = 0; slot < perPage; slot++)
            {
                var n = page * perPage + slot;
                if (n >= map.Count || map[n] is not { } real)
                    continue;
                if (real.Page < 0 || real.Page >= pages || real.Slot < 0 || real.Slot >= containerIcons[real.Page].Count)
                    continue;

                icons[page][slot] = containerIcons[real.Page][real.Slot];
                if (containerFlags.TryGetValue(real, out var flagged))
                    bySlot[(page, slot)] = flagged;
            }
        }

        return new DisplayLayout(name, icons, bySlot);
    }

    /// <summary>The layout when nothing is re-sorted: on-screen position = real position.</summary>
    public static List<(int Page, int Slot)?> Identity(int pages)
    {
        var map = new List<(int, int)?>();
        for (var n = 0; n < pages * PageMatcher.SlotsPerPage; n++)
            map.Add((n / PageMatcher.SlotsPerPage, n % PageMatcher.SlotsPerPage));
        return map;
    }
}
