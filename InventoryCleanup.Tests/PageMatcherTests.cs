using InventoryCleanup;
using Xunit;

namespace InventoryCleanup.Tests;

public class PageMatcherTests
{
    private const int Slots = PageMatcher.SlotsPerPage;

    private static uint[] Page(int seed, int filled = Slots)
    {
        var icons = new uint[Slots];
        for (var i = 0; i < filled; i++)
            icons[i] = (uint)(20000 + seed * 100 + i);
        return icons;
    }

    private static readonly IReadOnlyList<IReadOnlyList<uint>> Pages = [Page(0), Page(1), Page(2, 10), Page(3, 0)];

    [Fact]
    public void UsesTheHintWhenItMatches()
    {
        Assert.Equal(1, PageMatcher.Match(Page(1), Pages, hint: 1));
    }

    [Fact]
    public void IconsOverruleAWrongHint()
    {
        Assert.Equal(2, PageMatcher.Match(Page(2, 10), Pages, hint: 0));
    }

    [Fact]
    public void FallsBackToTheHintWhenNothingMatchesWell()
    {
        // e.g. icons couldn't be read at all (all zero) and page 4 is empty: still trust the tab.
        var unreadable = new uint[Slots];
        var pages = new List<IReadOnlyList<uint>> { Page(0), Page(1), Page(2), Page(3, 30) };
        Assert.Equal(1, PageMatcher.Match(unreadable, pages, hint: 1));
    }

    [Fact]
    public void ToleratesAFewSlotsChangingBeforeTheNextScan()
    {
        var moved = Page(2, 10);
        moved[0] = 0;
        moved[1] = 0;
        moved[20] = 12345;
        Assert.Equal(2, PageMatcher.Match(moved, Pages, hint: 0));
    }

    [Fact]
    public void HqIconsMatchNormalIcons()
    {
        var hq = Page(1).Select(i => i + 1_000_000).ToArray();
        Assert.Equal(1, PageMatcher.Match(hq, Pages, hint: 0));
    }

    [Fact]
    public void SlotStillShowingTheItemGetsHighlighted()
    {
        Assert.True(PageMatcher.SlotShows(20005, 20005, iconsReadable: true));
        Assert.True(PageMatcher.SlotShows(1_020_005, 20005, iconsReadable: true), "HQ copy");
    }

    [Fact]
    public void SlotThatNoLongerHoldsTheItemIsNotHighlighted()
    {
        // Sold/moved since the last scan, or the grid is showing a different bag than guessed.
        Assert.False(PageMatcher.SlotShows(0, 20005, iconsReadable: true), "slot is empty now");
        Assert.False(PageMatcher.SlotShows(30001, 20005, iconsReadable: true), "different item now");
    }

    [Fact]
    public void ScanIsTrustedWhenNoIconCouldBeRead()
    {
        Assert.True(PageMatcher.SlotShows(0, 20005, iconsReadable: false));
    }

    [Fact]
    public void ReturnsMinusOneWithoutAHintOrAMatch()
    {
        var unrelated = Enumerable.Range(0, Slots).Select(i => (uint)(90000 + i)).ToArray();
        Assert.Equal(-1, PageMatcher.Match(unrelated, Pages, hint: -1));
        Assert.Equal(0, PageMatcher.Match(Page(0), Pages, hint: -1));
    }
}
