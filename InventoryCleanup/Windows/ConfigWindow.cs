using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace InventoryCleanup.Windows;

public class ConfigWindow : Window
{
    private static readonly HighlightEffect[] Effects = Enum.GetValues<HighlightEffect>();
    private static readonly string[] EffectNames = Effects.Select(EffectName).ToArray();

    private readonly Plugin plugin;
    private double previewShownAt;

    public ConfigWindow(Plugin plugin) : base("Inventory Cleanup Settings###InventoryCleanupConfig")
    {
        Size = new Vector2(620, 640);
        SizeCondition = ImGuiCond.FirstUseEver;
        this.plugin = plugin;
    }

    public override void OnOpen() => previewShownAt = ImGui.GetTime();

    public static string EffectName(HighlightEffect effect) => effect switch
    {
        HighlightEffect.Border => "Just highlight border",
        HighlightEffect.Pulse => "Pulse",
        HighlightEffect.PulseOnce => "Pulse once",
        HighlightEffect.Glitter => "Glitter",
        HighlightEffect.Glint => "Glint / sparkle",
        _ => effect.ToString(),
    };

    public override void Draw()
    {
        using var tabs = ImRaii.TabBar("##tabs");
        if (!tabs)
            return;

        using (var tab = ImRaii.TabItem("Highlights"))
        {
            if (tab)
                DrawHighlights();
        }

        using (var tab = ImRaii.TabItem("Rules"))
        {
            if (tab)
                DrawRules();
        }

        using (var tab = ImRaii.TabItem("My overrides"))
        {
            if (tab)
                DrawOverrides();
        }
    }

    private void DrawHighlights()
    {
        var config = plugin.Configuration;
        var saved = false;

        var show = config.ShowHighlights;
        if (ImGui.Checkbox("Highlight items in my inventory", ref show))
        {
            config.ShowHighlights = show;
            saved = true;
        }

        var hover = config.ShowHoverReason;
        if (ImGui.Checkbox("In the item tooltip, color the name and say why it's highlighted", ref hover))
        {
            config.ShowHoverReason = hover;
            saved = true;
        }

        ImGui.Spacing();
        using (var table = ImRaii.Table("##styles", 4, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg))
        {
            if (table)
            {
                ImGui.TableSetupColumn("Category", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Color");
                ImGui.TableSetupColumn("Effect");
                ImGui.TableSetupColumn("Preview");
                ImGui.TableHeadersRow();

                foreach (var style in config.Styles)
                {
                    using var id = ImRaii.PushId((int)style.Category);
                    ImGui.TableNextRow();

                    ImGui.TableNextColumn();
                    var enabled = style.Enabled;
                    if (ImGui.Checkbox(Configuration.Label(style.Category), ref enabled))
                    {
                        style.Enabled = enabled;
                        plugin.SettingsChanged();
                    }

                    ImGui.TableNextColumn();
                    var color = style.Color;
                    if (ImGui.ColorEdit4("##color", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar))
                    {
                        style.Color = color;
                        saved = true;
                    }

                    ImGui.TableNextColumn();
                    var index = Array.IndexOf(Effects, style.Effect);
                    ImGui.SetNextItemWidth(150 * ImGuiHelpers.GlobalScale);
                    if (ImGui.Combo("##effect", ref index, EffectNames, EffectNames.Length))
                    {
                        style.Effect = Effects[index];
                        previewShownAt = ImGui.GetTime();
                        saved = true;
                    }

                    ImGui.TableNextColumn();
                    EffectPreview.Draw(style, config.Glow, previewShownAt);
                }
            }
        }

        if (ImGui.Button("Replay \"pulse once\""))
            previewShownAt = ImGui.GetTime();
        ImGui.SameLine();
        if (ImGui.Button("Reset colors and effects"))
        {
            config.ResetStyles();
            plugin.SettingsChanged();
        }

        ImGui.Separator();
        ImGui.Text("Look of all effects");

        var thickness = config.BorderThickness;
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderFloat("Border thickness", ref thickness, 1f, 6f, "%.1f"))
        {
            config.BorderThickness = thickness;
            saved = true;
        }

        var speed = config.EffectSpeed;
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderFloat("Animation speed", ref speed, 0.25f, 3f, "%.2fx"))
        {
            config.EffectSpeed = speed;
            saved = true;
        }

        var sparkles = config.SparkleCount;
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderInt("Glitter sparkles per slot", ref sparkles, 1, 8))
        {
            config.SparkleCount = sparkles;
            saved = true;
        }

        if (saved)
            config.Save();
    }

    private void DrawRules()
    {
        var config = plugin.Configuration;

        ImGui.TextWrapped("When an item fits several categories it gets the first one in this order: " +
                          string.Join(", ", Categorizer.Precedence.Select(Configuration.ShortLabel)) + ".");
        ImGui.Spacing();

        ImGui.Text("Outdated food and potions");
        var gap = config.ConsumableItemLevelGap;
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderInt("item levels below the newest", ref gap, 10, 300))
        {
            config.ConsumableItemLevelGap = gap;
            plugin.SettingsChanged();
        }

        ImGui.TextDisabled("Compared within its own kind (combat food, crafting food, stat potions, tisanes...).");
        if (plugin.NewestItemLevels.Count > 0)
        {
            ImGui.TextDisabled("Newest right now: " + string.Join(", ",
                plugin.NewestItemLevels.OrderBy(k => k.Key).Select(k => $"{Categorizer.KindLabel(k.Key)} {k.Value}")));
        }

        ImGui.Spacing();
        ImGui.Text("Outdated materia");
        var grade = config.OutdatedMateriaMaxGrade;
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderInt("highest outdated grade", ref grade, 1, 12, Categorizer.Roman(grade)))
        {
            config.OutdatedMateriaMaxGrade = grade;
            plugin.SettingsChanged();
        }

        ImGui.Spacing();
        ImGui.Text("Use it or sell it");
        var unlearned = config.IncludeUnlearnedUnlocks;
        if (ImGui.Checkbox("Also highlight unlock items I haven't learned yet (to remind me to use them)", ref unlearned))
        {
            config.IncludeUnlearnedUnlocks = unlearned;
            plugin.SettingsChanged();
        }

        ImGui.Spacing();
        ImGui.Text("Seasonal event items");
        var hold = config.HoldUnknownSeasonalDuringEvents;
        if (ImGui.Checkbox("While an event is running, don't highlight seasonal items I can't tie to a past event", ref hold))
        {
            config.HoldUnknownSeasonalDuringEvents = hold;
            plugin.SettingsChanged();
        }

        ImGui.TextDisabled(plugin.GameState.ActiveFestivals.Count > 0
            ? $"Seasonal events running now: {plugin.GameState.ActiveFestivals.Count}"
            : "No seasonal event is running right now.");
    }

    private void DrawOverrides()
    {
        var config = plugin.Configuration;
        ImGui.TextWrapped("Right-click any item in your inventory and pick \"Cleanup: never highlight this\" or \"Cleanup: mark as junk\" to add it here.");
        ImGui.Spacing();

        DrawOverrideList("Never highlighted", config.IgnoredItems);
        ImGui.Spacing();
        DrawOverrideList("Always junk", config.ForcedJunk);
    }

    private void DrawOverrideList(string title, System.Collections.Generic.HashSet<uint> set)
    {
        ImGui.Text($"{title} ({set.Count})");
        uint? remove = null;
        foreach (var id in set.OrderBy(id => ItemName(id)))
        {
            using var pushed = ImRaii.PushId((int)id);
            if (ImGui.SmallButton("Remove"))
                remove = id;
            ImGui.SameLine();
            ImGui.Text(ItemName(id));
        }

        if (remove is { } item)
        {
            set.Remove(item);
            plugin.SettingsChanged();
        }
    }

    private string ItemName(uint id) =>
        plugin.Facts != null && plugin.Facts.TryGetValue(id, out var facts) ? facts.Name : $"Item {id}";
}
