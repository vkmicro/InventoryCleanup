using System.Numerics;
using InventoryCleanup;
using Xunit;

namespace InventoryCleanup.Tests;

public class ScreenRegionsTests
{
    private static readonly ScreenRect Screen = new(new Vector2(0, 0), new Vector2(1000, 800));

    private static ScreenRect Rect(float x0, float y0, float x1, float y1) => new(new Vector2(x0, y0), new Vector2(x1, y1));

    private static bool Covered(IEnumerable<ScreenRect> regions, Vector2 point) =>
        regions.Any(r => point.X >= r.Min.X && point.X < r.Max.X && point.Y >= r.Min.Y && point.Y < r.Max.Y);

    private static float Area(IEnumerable<ScreenRect> regions) =>
        regions.Sum(r => (r.Max.X - r.Min.X) * (r.Max.Y - r.Min.Y));

    [Fact]
    public void NoPopupsLeavesTheWholeScreen()
    {
        Assert.Equal([Screen], ScreenRegions.Visible(Screen, []));
    }

    [Fact]
    public void TooltipAreaIsCutOut()
    {
        var tooltip = Rect(100, 300, 500, 700);
        var visible = ScreenRegions.Visible(Screen, [tooltip]);

        Assert.False(Covered(visible, new Vector2(300, 500)), "inside the tooltip is not drawn");
        Assert.True(Covered(visible, new Vector2(50, 500)), "left of it is");
        Assert.True(Covered(visible, new Vector2(600, 500)), "right of it is");
        Assert.True(Covered(visible, new Vector2(300, 100)), "above it is");
        Assert.True(Covered(visible, new Vector2(300, 750)), "below it is");
        Assert.Equal(1000 * 800 - 400 * 400, Area(visible), 1);
    }

    [Fact]
    public void PiecesNeverOverlapSoNothingIsDrawnTwice()
    {
        var visible = ScreenRegions.Visible(Screen, [Rect(100, 100, 400, 400), Rect(300, 300, 600, 650), Rect(-50, 700, 80, 900)]);
        for (var i = 0; i < visible.Count; i++)
        {
            for (var j = i + 1; j < visible.Count; j++)
                Assert.False(visible[i].Overlaps(visible[j]), $"{visible[i]} overlaps {visible[j]}");
        }

        // Screen minus the union of the three holes (two overlap by 100x100; the third is clipped to 80x100).
        var holes = 300 * 300 + 300 * 350 - 100 * 100 + 80 * 100;
        Assert.Equal(1000 * 800 - holes, Area(visible), 1);
    }

    [Fact]
    public void PopupOffScreenOrEmptyChangesNothing()
    {
        Assert.Equal([Screen], ScreenRegions.Visible(Screen, [Rect(2000, 2000, 2100, 2100), Rect(10, 10, 10, 50)]));
    }

    [Fact]
    public void PopupCoveringEverythingLeavesNothing()
    {
        Assert.Empty(ScreenRegions.Visible(Screen, [Rect(-10, -10, 2000, 2000)]));
    }
}
