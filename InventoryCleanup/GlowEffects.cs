using System;
using System.Collections.Generic;
using System.Numerics;

namespace InventoryCleanup;

public enum HighlightEffect
{
    Border = 0,
    Pulse = 1,
    PulseOnce = 2,
    Glitter = 3,
    Glint = 4,
}

public enum PrimitiveKind
{
    /// <summary>Rectangle outline from A (min) to B (max), Size = thickness.</summary>
    Rect,
    /// <summary>Line from A to B, Size = thickness.</summary>
    Line,
    /// <summary>Four-pointed star centred on A, Size = radius.</summary>
    Sparkle,
}

public readonly record struct GlowPrimitive(PrimitiveKind Kind, Vector2 A, Vector2 B, Vector4 Color, float Size);

public sealed record GlowSettings
{
    public float Thickness { get; init; } = 2f;
    public float Speed { get; init; } = 1f;
    public int SparkleCount { get; init; } = 3;
}

/// <summary>
/// Works out what to draw for one highlighted slot at a moment in time. Pure math, no drawing,
/// so the animation can be tested; <c>InventoryOverlay</c> turns the primitives into ImGui calls.
/// </summary>
public static class GlowEffects
{
    public const float PulseOnceSeconds = 1.2f;
    private const float PulseSeconds = 1.25f;
    private const float GlitterCycleSeconds = 1.4f;
    private const float GlintLapSeconds = 2.4f;
    private const float GlintTail = 0.14f;
    private const int GlintTailSegments = 7;

    public static List<GlowPrimitive> Compute(
        HighlightEffect effect, Vector2 min, Vector2 max, Vector4 color, GlowSettings settings,
        double time, double shownAt, int seed)
    {
        var output = new List<GlowPrimitive>();
        var speed = Math.Max(0.05f, settings.Speed);
        var thickness = Math.Max(0.5f, settings.Thickness);

        switch (effect)
        {
            case HighlightEffect.Pulse:
            {
                var phase = 0.5f + 0.5f * MathF.Sin((float)(time * speed / PulseSeconds * 2 * Math.PI));
                AddPulse(output, min, max, color, thickness, phase);
                break;
            }
            case HighlightEffect.PulseOnce:
            {
                var progress = (float)((time - shownAt) * speed / PulseOnceSeconds);
                if (progress is >= 0 and < 1)
                    AddPulse(output, min, max, color, thickness, MathF.Sin(progress * MathF.PI));
                else
                    output.Add(new GlowPrimitive(PrimitiveKind.Rect, min, max, color, thickness));
                break;
            }
            case HighlightEffect.Glitter:
                output.Add(new GlowPrimitive(PrimitiveKind.Rect, min, max, color, thickness));
                AddGlitter(output, min, max, color, thickness, speed, settings.SparkleCount, time, seed);
                break;
            case HighlightEffect.Glint:
                output.Add(new GlowPrimitive(PrimitiveKind.Rect, min, max, color, thickness));
                AddGlint(output, min, max, color, thickness, speed, time, seed);
                break;
            default:
                output.Add(new GlowPrimitive(PrimitiveKind.Rect, min, max, color, thickness));
                break;
        }

        return output;
    }

    /// <summary>A border that breathes, plus a soft outer glow that grows with <paramref name="phase"/> (0..1).</summary>
    private static void AddPulse(List<GlowPrimitive> output, Vector2 min, Vector2 max, Vector4 color, float thickness, float phase)
    {
        phase = Math.Clamp(phase, 0f, 1f);
        var spread = new Vector2(thickness * (1 + 2.5f * phase));
        output.Add(new GlowPrimitive(PrimitiveKind.Rect, min - spread, max + spread, WithAlpha(color, color.W * 0.35f * phase), thickness * 2));
        output.Add(new GlowPrimitive(PrimitiveKind.Rect, min, max, WithAlpha(color, color.W * (0.55f + 0.45f * phase)), thickness));
    }

    /// <summary>Little stars that pop up at random spots on the border, twinkle and fade, then move.</summary>
    private static void AddGlitter(
        List<GlowPrimitive> output, Vector2 min, Vector2 max, Vector4 color, float thickness, float speed, int count,
        double time, int seed)
    {
        var sparkleColor = Lighten(color, 0.6f);
        for (var i = 0; i < Math.Clamp(count, 0, 12); i++)
        {
            var local = time * speed / GlitterCycleSeconds + Hash01(seed, i, -1);
            var cycle = (int)Math.Floor(local);
            var twinkle = MathF.Sin((float)(local - cycle) * MathF.PI);
            var position = PerimeterPoint(min, max, Hash01(seed, i, cycle));
            var radius = thickness * (1.2f + 2.6f * twinkle);
            output.Add(new GlowPrimitive(PrimitiveKind.Sparkle, position, position, WithAlpha(sparkleColor, color.W * twinkle), radius));
        }
    }

    /// <summary>A bright point that runs around the border with a fading tail, like light catching an edge.</summary>
    private static void AddGlint(
        List<GlowPrimitive> output, Vector2 min, Vector2 max, Vector4 color, float thickness, float speed,
        double time, int seed)
    {
        var head = Frac(time * speed / GlintLapSeconds + Hash01(seed, 0, -2) * 0.2);
        var glintColor = Lighten(color, 0.7f);
        for (var s = 0; s < GlintTailSegments; s++)
        {
            var from = head - GlintTail * (s + 1) / GlintTailSegments;
            var to = head - GlintTail * s / GlintTailSegments;
            var fade = 1f - (float)s / GlintTailSegments;
            output.Add(new GlowPrimitive(PrimitiveKind.Line,
                PerimeterPoint(min, max, Frac(from)), PerimeterPoint(min, max, Frac(to)),
                WithAlpha(glintColor, color.W * fade), thickness * (1 + fade)));
        }

        var point = PerimeterPoint(min, max, head);
        output.Add(new GlowPrimitive(PrimitiveKind.Sparkle, point, point, WithAlpha(glintColor, color.W), thickness * 3f));
    }

    /// <summary>A point on the rectangle's edge, clockwise from the top-left corner, for <paramref name="u"/> in [0, 1).</summary>
    public static Vector2 PerimeterPoint(Vector2 min, Vector2 max, double u)
    {
        var width = max.X - min.X;
        var height = max.Y - min.Y;
        var distance = (float)(Frac(u) * 2 * (width + height));
        if (distance < width)
            return new Vector2(min.X + distance, min.Y);
        distance -= width;
        if (distance < height)
            return new Vector2(max.X, min.Y + distance);
        distance -= height;
        if (distance < width)
            return new Vector2(max.X - distance, max.Y);
        distance -= width;
        return new Vector2(min.X, max.Y - Math.Min(distance, height));
    }

    /// <summary>Repeatable pseudo-random number in [0, 1) for the same inputs.</summary>
    public static double Hash01(int a, int b, int c)
    {
        unchecked
        {
            var h = (uint)a * 0x9E3779B1u ^ (uint)b * 0x85EBCA77u ^ (uint)c * 0xC2B2AE3Du;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return (h & 0xFFFFFF) / (double)0x1000000;
        }
    }

    private static double Frac(double value) => value - Math.Floor(value);

    private static Vector4 WithAlpha(Vector4 color, float alpha) => color with { W = Math.Clamp(alpha, 0f, 1f) };

    private static Vector4 Lighten(Vector4 color, float amount) =>
        Vector4.Lerp(color, new Vector4(1, 1, 1, color.W), amount);
}
