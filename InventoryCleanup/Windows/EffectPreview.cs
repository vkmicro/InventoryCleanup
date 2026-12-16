using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace InventoryCleanup.Windows;

/// <summary>Draws a small animated slot inside a window so effect and color changes can be seen right away.</summary>
public static class EffectPreview
{
    public static void Draw(CategoryStyle style, GlowSettings glow, double shownAt, float size = 26f)
    {
        var scaled = size * ImGuiHelpers.GlobalScale;
        var pad = new Vector2(6 * ImGuiHelpers.GlobalScale);
        ImGui.Dummy(new Vector2(scaled) + pad * 2);

        var min = ImGui.GetItemRectMin() + pad;
        var max = min + new Vector2(scaled);
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(min, max, ImGui.ColorConvertFloat4ToU32(new Vector4(0.12f, 0.12f, 0.14f, 1f)), 3f);
        if (!style.Enabled)
            return;

        var primitives = GlowEffects.Compute(style.Effect, min, max, style.Color, glow, ImGui.GetTime(), shownAt, (int)style.Category);
        InventoryOverlay.DrawPrimitives(drawList, primitives);
    }
}
