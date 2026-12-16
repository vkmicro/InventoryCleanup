using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace InventoryCleanup;

/// <summary>
/// Draws the highlight effects on top of the game's inventory windows. Handles all three inventory
/// layouts (normal, "open all bags" large, and expanded) by finding their slot grids each frame.
/// </summary>
public sealed unsafe class InventoryOverlay
{
    private delegate int HintReader();

    /// <summary>Game popups that sit on top of the inventory; highlights are cut out where they cover it.</summary>
    private static readonly string[] Covers =
    [
        "ItemDetail", "ItemDetailCompare", "ActionDetail", "Tooltip", "ContextMenu", "AddonContextSub",
        "ContextIconMenu", "InputNumeric", "SelectYesno", "SelectString", "ItemSearch",
    ];

    // Room for glow and sparkles that reach past the slot's edge.
    private const float EffectMargin = 16f;

    private readonly Plugin plugin;
    private readonly Dictionary<string, double> visibleSince = [];
    private readonly (string Grid, HintReader Hint)[] grids;

    public InventoryOverlay(Plugin plugin)
    {
        this.plugin = plugin;
        grids =
        [
            ("InventoryGrid", () => TabIndex("Inventory")),
            ("InventoryGrid0", () => TabIndex("InventoryLarge") * 2),
            ("InventoryGrid1", () => TabIndex("InventoryLarge") * 2 + 1),
            ("InventoryGrid0E", () => 0),
            ("InventoryGrid1E", () => 1),
            ("InventoryGrid2E", () => 2),
            ("InventoryGrid3E", () => 3),
        ];
    }

    public void Draw()
    {
        var config = plugin.Configuration;
        var layouts = plugin.Scanner.Layouts;
        if (!config.ShowHighlights || Plugin.GameGui.GameUiHidden || layouts.Count == 0)
        {
            visibleSince.Clear();
            return;
        }

        var time = ImGui.GetTime();
        var drawList = ImGui.GetBackgroundDrawList();
        var offset = ImGui.GetMainViewport().Pos;
        var glow = config.Glow;
        var screen = new ScreenRect(offset, offset + ImGui.GetMainViewport().Size);
        var visible = ScreenRegions.Visible(screen, CoveringPopups(offset));

        foreach (var (name, hint) in grids)
        {
            var grid = Plugin.GameGui.GetAddonByName<AddonInventoryGrid>(name);
            if (grid == null || !grid->AtkUnitBase.IsVisible)
            {
                visibleSince.Remove(name);
                continue;
            }

            if (!visibleSince.TryGetValue(name, out var shownAt))
                visibleSince[name] = shownAt = time;

            var slots = grid->Slots;
            var icons = new uint[slots.Length];
            for (var i = 0; i < slots.Length; i++)
                icons[i] = ReadIcon(slots[i].Value);

            var (layoutIndex, page) = PageMatcher.MatchLayout(icons, layouts.Select(l => l.PageIcons).ToList(),
                plugin.Scanner.PreferredLayout, hint());
            if (layoutIndex < 0)
                continue;

            var layout = layouts[layoutIndex];
            if (PageMatcher.Score(icons, layout.PageIcons[page]) >= icons.Length * PageMatcher.MinimumMatch)
                plugin.Scanner.PreferredLayout = layoutIndex;

            var iconsReadable = Array.Exists(icons, icon => icon != 0);
            for (var i = 0; i < slots.Length; i++)
            {
                if (!layout.BySlot.TryGetValue((page, i), out var flagged)
                    || !PageMatcher.SlotShows(icons[i], flagged.Icon, iconsReadable))
                    continue;
                if (!TryGetRect(slots[i].Value, offset, out var min, out var max))
                    continue;

                var style = config.Style(flagged.Flag.Category);
                var primitives = GlowEffects.Compute(style.Effect, min, max, style.Color, glow, time, shownAt, page * 100 + i);
                DrawClipped(drawList, primitives, new ScreenRect(min - new Vector2(EffectMargin), max + new Vector2(EffectMargin)), visible);
            }
        }
    }

    /// <summary>Draws the effect only in the uncovered parts of the screen it touches.</summary>
    private static void DrawClipped(ImDrawListPtr drawList, List<GlowPrimitive> primitives, ScreenRect bounds, List<ScreenRect> visible)
    {
        foreach (var region in visible)
        {
            if (!region.Overlaps(bounds))
                continue;
            drawList.PushClipRect(region.Min, region.Max, true);
            DrawPrimitives(drawList, primitives);
            drawList.PopClipRect();
        }
    }

    private static List<ScreenRect> CoveringPopups(Vector2 offset)
    {
        var covers = new List<ScreenRect>();
        foreach (var name in Covers)
        {
            var addon = Plugin.GameGui.GetAddonByName(name);
            if (addon.IsNull || !addon.IsVisible)
                continue;
            var min = offset + addon.Position;
            covers.Add(new ScreenRect(min, min + addon.ScaledSize));
        }

        return covers;
    }

    public static void DrawPrimitives(ImDrawListPtr drawList, List<GlowPrimitive> primitives)
    {
        foreach (var p in primitives)
        {
            if (p.Color.W <= 0.01f)
                continue;

            var color = ImGui.ColorConvertFloat4ToU32(p.Color);
            switch (p.Kind)
            {
                case PrimitiveKind.Rect:
                    drawList.AddRect(p.A, p.B, color, 3f, ImDrawFlags.None, p.Size);
                    break;
                case PrimitiveKind.Line:
                    drawList.AddLine(p.A, p.B, color, p.Size);
                    break;
                case PrimitiveKind.Sparkle:
                    DrawSparkle(drawList, p.A, p.Size, color);
                    break;
            }
        }
    }

    /// <summary>A four-pointed star: a long thin diamond each way, with a round core.</summary>
    private static void DrawSparkle(ImDrawListPtr drawList, Vector2 center, float radius, uint color)
    {
        var thin = radius * 0.22f;
        drawList.AddQuadFilled(center + new Vector2(0, -radius), center + new Vector2(thin, 0),
            center + new Vector2(0, radius), center + new Vector2(-thin, 0), color);
        drawList.AddQuadFilled(center + new Vector2(-radius, 0), center + new Vector2(0, -thin),
            center + new Vector2(radius, 0), center + new Vector2(0, thin), color);
        drawList.AddCircleFilled(center, Math.Max(1f, radius * 0.25f), color);
    }

    private static int TabIndex(string addonName)
    {
        return addonName switch
        {
            "Inventory" when Plugin.GameGui.GetAddonByName<AddonInventory>(addonName) is var a && a != null => a->TabIndex,
            "InventoryLarge" when Plugin.GameGui.GetAddonByName<AddonInventoryLarge>(addonName) is var a && a != null => a->TabIndex,
            _ => 0,
        };
    }

    /// <summary>The icon shown in a slot, or 0 when the slot looks empty.</summary>
    private static uint ReadIcon(AtkComponentDragDrop* slot)
    {
        if (slot == null || slot->AtkComponentIcon == null)
            return 0;
        var icon = slot->AtkComponentIcon;
        if (icon->IconImage == null || !icon->IconImage->AtkResNode.IsVisible())
            return 0;
        return icon->IconId;
    }

    private static bool TryGetRect(AtkComponentDragDrop* slot, Vector2 offset, out Vector2 min, out Vector2 max)
    {
        min = max = default;
        if (slot == null || slot->OwnerNode == null)
            return false;

        var node = &slot->OwnerNode->AtkResNode;
        if (!node->IsVisible())
            return false;

        // Screen size = node size times every scale on the way up (the root node carries the window scale).
        float scaleX = 1, scaleY = 1;
        for (var n = node; n != null; n = n->ParentNode)
        {
            scaleX *= n->ScaleX;
            scaleY *= n->ScaleY;
        }

        min = offset + new Vector2(node->ScreenX, node->ScreenY);
        max = min + new Vector2(node->Width * scaleX, node->Height * scaleY);
        return max.X > min.X && max.Y > min.Y;
    }
}
