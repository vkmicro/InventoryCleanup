using InventoryCleanup;
using Xunit;

namespace InventoryCleanup.Tests;

/// <summary>
/// The case from Vik's screenshots: the game shows items in a client-side sorted order, so an item
/// stored in bag 1 slot 21 can appear on page 2. Highlights must follow the on-screen order.
/// </summary>
public class DisplayOrderTests
{
    private const int Slots = PageMatcher.SlotsPerPage;

    private static readonly CleanupFlag Flag = new(CleanupCategory.Seasonal, "test");

    // Four bags; each item's icon is 1000 + bag * 100 + slot, so every position is recognisable.
    private static uint[][] ContainerIcons() =>
        Enumerable.Range(0, 4).Select(b => Enumerable.Range(0, Slots).Select(s => (uint)(1000 + b * 100 + s)).ToArray()).ToArray();

    private static FlaggedSlot Flagged(int bag, int slot) =>
        new(bag, slot, 1, (uint)(1000 + bag * 100 + slot), "Chocolate", 355, false, Flag);

    /// <summary>A sort order that reverses everything: on-screen position n shows real position 139 - n.</summary>
    private static List<(int Page, int Slot)?> Reversed()
    {
        var map = new List<(int, int)?>();
        for (var n = 0; n < 4 * Slots; n++)
        {
            var real = 4 * Slots - 1 - n;
            map.Add((real / Slots, real % Slots));
        }

        return map;
    }

    [Fact]
    public void IdentityLayoutKeepsRealPositions()
    {
        var chocolate = Flagged(0, 20);
        var layout = DisplayOrder.Build("unsorted", DisplayOrder.Identity(4), ContainerIcons(),
            new Dictionary<(int, int), FlaggedSlot> { [(0, 20)] = chocolate });

        Assert.Same(chocolate, layout.BySlot[(0, 20)]);
        Assert.Equal((0, 20), layout.PositionOf(chocolate));
        Assert.Equal(1020u, layout.PageIcons[0][20]);
    }

    [Fact]
    public void SortedLayoutMovesHighlightsToWhereTheItemIsShown()
    {
        // Bag 1 slot 21 (index 0, 20) is shown at on-screen position 139 - 20 = 119 = page 4, slot 15.
        var chocolate = Flagged(0, 20);
        var layout = DisplayOrder.Build("sorted", Reversed(), ContainerIcons(),
            new Dictionary<(int, int), FlaggedSlot> { [(0, 20)] = chocolate });

        Assert.False(layout.BySlot.ContainsKey((0, 20)));
        Assert.Same(chocolate, layout.BySlot[(3, 14)]);
        Assert.Equal((3, 14), layout.PositionOf(chocolate));
        Assert.Equal(1020u, layout.PageIcons[3][14]);
    }

    [Fact]
    public void MissingOrBadEntriesShowAsEmpty()
    {
        var map = new List<(int Page, int Slot)?> { null, (9, 0), (0, 99), (1, 2) };
        var layout = DisplayOrder.Build("partial", map, ContainerIcons(), new Dictionary<(int, int), FlaggedSlot>());

        Assert.Equal(0u, layout.PageIcons[0][0]);
        Assert.Equal(0u, layout.PageIcons[0][1]);
        Assert.Equal(0u, layout.PageIcons[0][2]);
        Assert.Equal(1102u, layout.PageIcons[0][3]);
        Assert.Equal(0u, layout.PageIcons[2][0]);
    }

    [Fact]
    public void MatcherPicksTheLayoutThatMatchesTheScreen()
    {
        var icons = ContainerIcons();
        var flags = new Dictionary<(int, int), FlaggedSlot>();
        var sorted = DisplayOrder.Build("sorted", Reversed(), icons, flags);
        var unsorted = DisplayOrder.Build("unsorted", DisplayOrder.Identity(4), icons, flags);
        var layouts = new[] { unsorted.PageIcons, sorted.PageIcons };

        // The window shows tab 2 of the sorted order; the unsorted layout is preferred and the tab says 2.
        var onScreen = sorted.PageIcons[1].ToArray();
        Assert.Equal((1, 1), PageMatcher.MatchLayout(onScreen, layouts, preferredLayout: 0, tabHint: 1));
    }

    [Fact]
    public void MatcherKeepsThePreferredLayoutWhenBothFit()
    {
        var icons = ContainerIcons();
        var flags = new Dictionary<(int, int), FlaggedSlot>();
        var a = DisplayOrder.Build("a", DisplayOrder.Identity(4), icons, flags);
        var b = DisplayOrder.Build("b", DisplayOrder.Identity(4), icons, flags);

        Assert.Equal((1, 2), PageMatcher.MatchLayout(a.PageIcons[2].ToArray(), [a.PageIcons, b.PageIcons], preferredLayout: 1, tabHint: 2));
    }
}
