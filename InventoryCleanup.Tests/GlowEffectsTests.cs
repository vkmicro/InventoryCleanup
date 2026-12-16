using System.Numerics;
using InventoryCleanup;
using Xunit;

namespace InventoryCleanup.Tests;

public class GlowEffectsTests
{
    private static readonly Vector2 Min = new(100, 200);
    private static readonly Vector2 Max = new(140, 240);
    private static readonly Vector4 Pink = new(1f, 0.45f, 0.78f, 1f);
    private static readonly GlowSettings Settings = new();

    private static List<GlowPrimitive> At(HighlightEffect effect, double time, double shownAt = 0, int seed = 7) =>
        GlowEffects.Compute(effect, Min, Max, Pink, Settings, time, shownAt, seed);

    [Fact]
    public void BorderIsOneStaticRectangle()
    {
        var a = At(HighlightEffect.Border, 0.3);
        var b = At(HighlightEffect.Border, 5.7);
        var rect = Assert.Single(a);
        Assert.Equal(PrimitiveKind.Rect, rect.Kind);
        Assert.Equal(Min, rect.A);
        Assert.Equal(Max, rect.B);
        Assert.Equal(Pink, rect.Color);
        Assert.Equal(a, b);
    }

    [Fact]
    public void PulseChangesOverTimeAndStaysInRange()
    {
        var alphas = new HashSet<float>();
        for (var t = 0.0; t < 3; t += 0.05)
        {
            foreach (var p in At(HighlightEffect.Pulse, t))
            {
                Assert.InRange(p.Color.W, 0f, 1f);
                alphas.Add(MathF.Round(p.Color.W, 2));
            }
        }

        Assert.True(alphas.Count > 10, "pulse should animate");
    }

    [Fact]
    public void PulseOnceSettlesToAPlainBorder()
    {
        var during = At(HighlightEffect.PulseOnce, 10.5, shownAt: 10);
        var after = At(HighlightEffect.PulseOnce, 10 + GlowEffects.PulseOnceSeconds + 0.01, shownAt: 10);
        var muchLater = At(HighlightEffect.PulseOnce, 500, shownAt: 10);

        Assert.True(during.Count > 1, "pulses while it's playing");
        Assert.Equal(At(HighlightEffect.Border, 0), after);
        Assert.Equal(after, muchLater);
    }

    [Fact]
    public void PulseOnceReplaysWhenShownAgain()
    {
        Assert.True(At(HighlightEffect.PulseOnce, 100.5, shownAt: 100).Count > 1);
    }

    [Fact]
    public void FasterSpeedFinishesPulseOnceSooner()
    {
        var fast = Settings with { Speed = 2f };
        var t = GlowEffects.PulseOnceSeconds * 0.6;
        Assert.Single(GlowEffects.Compute(HighlightEffect.PulseOnce, Min, Max, Pink, fast, t, 0, 1));
        Assert.True(GlowEffects.Compute(HighlightEffect.PulseOnce, Min, Max, Pink, Settings, t, 0, 1).Count > 1);
    }

    [Fact]
    public void GlitterAddsTheConfiguredNumberOfSparklesOnTheBorder()
    {
        var settings = Settings with { SparkleCount = 5 };
        var primitives = GlowEffects.Compute(HighlightEffect.Glitter, Min, Max, Pink, settings, 1.234, 0, 3);
        var sparkles = primitives.Where(p => p.Kind == PrimitiveKind.Sparkle).ToList();
        Assert.Equal(5, sparkles.Count);
        Assert.Single(primitives, p => p.Kind == PrimitiveKind.Rect);
        foreach (var s in sparkles)
            AssertOnBorder(s.A);
    }

    [Fact]
    public void GlitterIsRepeatableButMoves()
    {
        Assert.Equal(At(HighlightEffect.Glitter, 2.0), At(HighlightEffect.Glitter, 2.0));

        var positions = new HashSet<Vector2>();
        for (var t = 0.0; t < 10; t += 0.5)
        {
            foreach (var s in At(HighlightEffect.Glitter, t).Where(p => p.Kind == PrimitiveKind.Sparkle))
                positions.Add(s.A);
        }

        Assert.True(positions.Count > 6, "sparkles should jump to new spots");
    }

    [Fact]
    public void DifferentSlotsGlitterDifferently()
    {
        Assert.NotEqual(At(HighlightEffect.Glitter, 2.0, seed: 1), At(HighlightEffect.Glitter, 2.0, seed: 2));
    }

    [Fact]
    public void GlintHeadTravelsAroundTheBorder()
    {
        Vector2 Head(double t) => At(HighlightEffect.Glint, t).Last(p => p.Kind == PrimitiveKind.Sparkle).A;

        var a = Head(0.1);
        var b = Head(0.6);
        AssertOnBorder(a);
        AssertOnBorder(b);
        Assert.NotEqual(a, b);
        Assert.Contains(At(HighlightEffect.Glint, 0.1), p => p.Kind == PrimitiveKind.Line);
    }

    [Fact]
    public void ColorAlphaScalesEffects()
    {
        var faint = Pink with { W = 0.3f };
        foreach (var effect in Enum.GetValues<HighlightEffect>())
        {
            foreach (var p in GlowEffects.Compute(effect, Min, Max, faint, Settings, 0.4, 0, 1))
                Assert.True(p.Color.W <= 0.3f + 1e-4, $"{effect} drew alpha {p.Color.W}");
        }
    }

    [Theory]
    [InlineData(0.0, 100, 200)]
    [InlineData(0.125, 120, 200)]
    [InlineData(0.25, 140, 200)]
    [InlineData(0.5, 140, 240)]
    [InlineData(0.75, 100, 240)]
    [InlineData(0.875, 100, 220)]
    [InlineData(1.0, 100, 200)]
    public void PerimeterPointWalksClockwise(double u, float x, float y)
    {
        var p = GlowEffects.PerimeterPoint(Min, Max, u);
        Assert.Equal(x, p.X, 3);
        Assert.Equal(y, p.Y, 3);
    }

    [Fact]
    public void HashIsInRangeAndRepeatable()
    {
        for (var i = 0; i < 1000; i++)
        {
            var h = GlowEffects.Hash01(i, i * 3, -i);
            Assert.InRange(h, 0, 0.9999999);
            Assert.Equal(h, GlowEffects.Hash01(i, i * 3, -i));
        }
    }

    private static void AssertOnBorder(Vector2 p)
    {
        const float e = 0.01f;
        Assert.InRange(p.X, Min.X - e, Max.X + e);
        Assert.InRange(p.Y, Min.Y - e, Max.Y + e);
        var onEdge = MathF.Abs(p.X - Min.X) < e || MathF.Abs(p.X - Max.X) < e
                     || MathF.Abs(p.Y - Min.Y) < e || MathF.Abs(p.Y - Max.Y) < e;
        Assert.True(onEdge, $"{p} is not on the border");
    }
}
