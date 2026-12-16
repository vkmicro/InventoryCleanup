using System.Collections.Generic;

namespace InventoryCleanup;

/// <summary>
/// Works out which inventory page (bag 1-4) an on-screen inventory grid is showing, by comparing the icons
/// in the grid with the icons the plugin expects on each page. The window's tab number is only a hint,
/// so a misread tab never puts highlights on the wrong items.
/// </summary>
public static class PageMatcher
{
    public const int SlotsPerPage = 35;

    // HQ icons are the normal icon + 1,000,000.
    private const uint HqIconOffset = 1_000_000;

    /// <summary>Share of slots that must match before the icons overrule the tab hint.</summary>
    public const double MinimumMatch = 0.8;

    public static int Match(IReadOnlyList<uint> gridIcons, IReadOnlyList<IReadOnlyList<uint>> pageIcons, int hint)
    {
        var bestPage = -1;
        var bestScore = -1;
        var hintScore = -1;
        for (var page = 0; page < pageIcons.Count; page++)
        {
            var score = Score(gridIcons, pageIcons[page]);
            if (page == hint)
                hintScore = score;
            if (score > bestScore)
            {
                bestScore = score;
                bestPage = page;
            }
        }

        var hintValid = hint >= 0 && hint < pageIcons.Count;
        if (!hintValid)
            return bestScore >= gridIcons.Count * MinimumMatch ? bestPage : -1;
        if (bestScore > hintScore && bestScore >= gridIcons.Count * MinimumMatch)
            return bestPage;
        return hint;
    }

    /// <summary>
    /// Like <see cref="Match"/>, but across several candidate layouts (each a list of pages). The hint is the
    /// preferred layout plus the window's tab. Returns (-1, -1) when nothing fits.
    /// </summary>
    public static (int Layout, int Page) MatchLayout(
        IReadOnlyList<uint> gridIcons, IReadOnlyList<IReadOnlyList<IReadOnlyList<uint>>> layouts, int preferredLayout, int tabHint)
    {
        var candidates = new List<IReadOnlyList<uint>>();
        var owners = new List<(int Layout, int Page)>();
        var hint = -1;
        for (var layout = 0; layout < layouts.Count; layout++)
        {
            for (var page = 0; page < layouts[layout].Count; page++)
            {
                if (layout == preferredLayout && page == tabHint)
                    hint = candidates.Count;
                candidates.Add(layouts[layout][page]);
                owners.Add((layout, page));
            }
        }

        var index = Match(gridIcons, candidates, hint);
        return index < 0 ? (-1, -1) : owners[index];
    }

    /// <summary>
    /// Whether a slot on screen still shows the item the scan flagged there. When the grid's icons can be
    /// read at all, a highlight is only drawn on a slot showing that item's icon, so nothing stale or from
    /// another bag gets highlighted. If no icon in the grid could be read, the scan is trusted.
    /// </summary>
    public static bool SlotShows(uint gridIcon, uint expectedIcon, bool iconsReadable)
    {
        if (!iconsReadable)
            return true;
        return gridIcon != 0 && gridIcon % HqIconOffset == expectedIcon % HqIconOffset;
    }

    public static int Score(IReadOnlyList<uint> gridIcons, IReadOnlyList<uint> expected)
    {
        var score = 0;
        for (var i = 0; i < gridIcons.Count; i++)
        {
            var want = i < expected.Count ? expected[i] : 0;
            if (gridIcons[i] % HqIconOffset == want % HqIconOffset)
                score++;
        }

        return score;
    }
}
