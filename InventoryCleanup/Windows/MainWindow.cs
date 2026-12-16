using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace InventoryCleanup.Windows;

/// <summary>Lists every flagged item in bags 1-4, grouped by category.</summary>
public class MainWindow : Window
{
    private readonly Plugin plugin;
    private double openedAt;

    public MainWindow(Plugin plugin) : base("Inventory Cleanup###InventoryCleanupMain")
    {
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(480, 300),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
        Size = new Vector2(720, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
        this.plugin = plugin;
    }

    public override void OnOpen() => openedAt = ImGui.GetTime();

    public override void Draw()
    {
        var config = plugin.Configuration;

        if (plugin.LoadError != null)
            ImGui.TextColored(new Vector4(1, 0.4f, 0.4f, 1), $"Could not read item data: {plugin.LoadError}");
        else if (plugin.Facts == null)
            ImGui.Text("Reading item data...");

        var show = config.ShowHighlights;
        if (ImGui.Checkbox("Highlight items in my inventory", ref show))
        {
            config.ShowHighlights = show;
            config.Save();
        }

        var scale = ImGuiHelpers.GlobalScale;
        ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - (220 + ImGui.GetStyle().ItemSpacing.X) * scale);
        if (ImGui.Button("Refresh inventory", new Vector2(140 * scale, 0)))
            plugin.RefreshInventory();
        if (ImGui.IsItemHovered() && plugin.Scanner.LastScan != default)
            ImGui.SetTooltip($"Last scanned {plugin.Scanner.LastScan:T}");

        ImGui.SameLine();
        if (ImGui.Button("Settings", new Vector2(80 * scale, 0)))
            plugin.ToggleConfigUi();

        DrawGlamourStatus();
        ImGui.Separator();
        DrawSummary();
        ImGui.Separator();
        DrawTable();
    }

    private void DrawGlamourStatus()
    {
        var state = plugin.GameState;
        var dresser = state.HasSeenDresser
            ? $"Glamour dresser: {state.Dresser.Count} items remembered"
            : "Glamour dresser: not seen yet, open it once so I can read it";
        var armoire = state.HasSeenArmoire
            ? $"Armoire: {state.Armoire.Count} items remembered"
            : "Armoire: not seen yet, open it once so I can read it";
        ImGui.TextDisabled($"{dresser}.  {armoire}.");
    }

    private void DrawSummary()
    {
        var config = plugin.Configuration;
        var glow = config.Glow;
        foreach (var category in Enum.GetValues<CleanupCategory>())
        {
            var style = config.Style(category);
            var count = plugin.Scanner.Flagged.Count(f => f.Flag.Category == category);
            using (ImRaii.Group())
            {
                EffectPreview.Draw(style, glow, openedAt, 18f);
                ImGui.SameLine();
                ImGui.SetCursorPosY(ImGui.GetCursorPosY() + 6 * ImGuiHelpers.GlobalScale);
                ImGui.Text(style.Enabled ? $"{count}  {Configuration.Label(category)}" : $"off  {Configuration.Label(category)}");
            }
        }
    }

    private void DrawTable()
    {
        var flagged = plugin.Scanner.Flagged
            .OrderBy(f => f.Flag.Category)
            .ThenBy(f => f.Name)
            .ToList();
        if (flagged.Count == 0)
        {
            ImGui.TextDisabled("Nothing to clean up in bags 1-4.");
            return;
        }

        using var table = ImRaii.Table("##flagged", 5,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable | ImGuiTableFlags.BordersInnerV);
        if (!table)
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Category", ImGuiTableColumnFlags.WidthFixed, 80 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch, 2);
        ImGui.TableSetupColumn("Qty", ImGuiTableColumnFlags.WidthFixed, 36 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("Where", ImGuiTableColumnFlags.WidthFixed, 90 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("Why", ImGuiTableColumnFlags.WidthStretch, 3);
        ImGui.TableHeadersRow();

        foreach (var slot in flagged)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextColored(plugin.Configuration.Style(slot.Flag.Category).Color, Configuration.ShortLabel(slot.Flag.Category));

            ImGui.TableNextColumn();
            ImGui.Selectable($"{slot.Name}{(slot.IsHq ? " (HQ)" : "")}##{slot.Page}-{slot.Slot}", false, ImGuiSelectableFlags.SpanAllColumns);
            DrawRowMenu(slot);

            ImGui.TableNextColumn();
            ImGui.Text(slot.Quantity.ToString());
            ImGui.TableNextColumn();
            // Shown as the page tab and slot you'd see in the inventory window, after the game's sorting.
            var shown = plugin.Scanner.CurrentLayout?.PositionOf(slot) ?? (slot.Page, slot.Slot);
            ImGui.Text($"Page {shown.Page + 1}, slot {shown.Slot + 1}");
            ImGui.TableNextColumn();
            ImGui.TextWrapped(slot.Flag.Reason);
        }
    }

    private void DrawRowMenu(FlaggedSlot slot)
    {
        using var popup = ImRaii.ContextPopupItem($"##menu{slot.Page}-{slot.Slot}");
        if (!popup)
            return;

        var config = plugin.Configuration;
        if (ImGui.Selectable("Never highlight this item"))
        {
            config.IgnoredItems.Add(slot.ItemId);
            config.ForcedJunk.Remove(slot.ItemId);
            plugin.SettingsChanged();
        }

        if (slot.Flag.Category != CleanupCategory.Junk && ImGui.Selectable("Mark as junk"))
        {
            config.ForcedJunk.Add(slot.ItemId);
            plugin.SettingsChanged();
        }
    }
}
