using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Configuration;

namespace InventoryCleanup;

[Serializable]
public class CategoryStyle
{
    public CleanupCategory Category { get; set; }
    public bool Enabled { get; set; } = true;
    public Vector4 Color { get; set; } = Vector4.One;
    public HighlightEffect Effect { get; set; } = HighlightEffect.Glitter;
}

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 0;

    public bool ShowHighlights { get; set; } = true;
    // Colors the item name in the game's tooltip and adds a "Cleanup:" line saying why.
    public bool ShowHoverReason { get; set; } = true;
    public float BorderThickness { get; set; } = 2f;
    public float EffectSpeed { get; set; } = 1f;
    public int SparkleCount { get; set; } = 3;

    // Filled by Migrate(), not here: the settings loader adds to lists instead of replacing them,
    // so defaults put in the initializer would get duplicated on every load.
    public List<CategoryStyle> Styles { get; set; } = [];

    public int ConsumableItemLevelGap { get; set; } = Categorizer.DefaultConsumableItemLevelGap;
    public bool IncludeUnlearnedUnlocks { get; set; } = true;
    public bool HoldUnknownSeasonalDuringEvents { get; set; } = true;
    public int OutdatedMateriaMaxGrade { get; set; } = Categorizer.DefaultOutdatedMateriaMaxGrade;

    public HashSet<uint> IgnoredItems { get; set; } = [];
    public HashSet<uint> ForcedJunk { get; set; } = [];

    // Remembered per character, because the game only loads these while you have the dresser/armoire open.
    public Dictionary<ulong, HashSet<uint>> DresserByCharacter { get; set; } = [];
    public Dictionary<ulong, HashSet<uint>> ArmoireByCharacter { get; set; } = [];

    public static CategoryStyle DefaultStyle(CleanupCategory category) => category switch
    {
        CleanupCategory.Junk => new CategoryStyle
            { Category = category, Color = new Vector4(1f, 1f, 1f, 1f), Effect = HighlightEffect.Glitter },
        CleanupCategory.Seasonal => new CategoryStyle
            { Category = category, Color = new Vector4(0.25f, 1f, 0.4f, 1f), Effect = HighlightEffect.Glitter },
        CleanupCategory.OutdatedConsumable => new CategoryStyle
            { Category = category, Color = new Vector4(1f, 0.88f, 0.15f, 1f), Effect = HighlightEffect.Glint },
        CleanupCategory.InGlamour => new CategoryStyle
            { Category = category, Color = new Vector4(0.68f, 0.35f, 1f, 1f), Effect = HighlightEffect.Glitter },
        CleanupCategory.UseOrSell => new CategoryStyle
            { Category = category, Color = new Vector4(1f, 0.45f, 0.78f, 1f), Effect = HighlightEffect.Glitter },
        CleanupCategory.TradeIn => new CategoryStyle
            { Category = category, Color = new Vector4(0.25f, 0.55f, 1f, 1f), Effect = HighlightEffect.Glitter },
        CleanupCategory.Furniture => new CategoryStyle
            { Category = category, Color = new Vector4(0.72f, 0.45f, 0.22f, 1f), Effect = HighlightEffect.Glitter },
        CleanupCategory.OutdatedMateria => new CategoryStyle
            { Category = category, Color = new Vector4(0.2f, 0.95f, 0.9f, 1f), Effect = HighlightEffect.Glitter },
        CleanupCategory.CraftingMaterial => new CategoryStyle
            { Category = category, Color = new Vector4(1f, 0.25f, 0.25f, 1f), Effect = HighlightEffect.Border },
        _ => new CategoryStyle { Category = category },
    };

    public static string Label(CleanupCategory category) => category switch
    {
        CleanupCategory.Junk => "Junk (only good for selling)",
        CleanupCategory.Seasonal => "Old seasonal event items",
        CleanupCategory.OutdatedConsumable => "Outdated food and potions",
        CleanupCategory.InGlamour => "Gear already in glamour dresser / armoire",
        CleanupCategory.UseOrSell => "Use it or sell it (minions, emotes, cards...)",
        CleanupCategory.TradeIn => "Trade it in for something (tokens, totems...)",
        CleanupCategory.Furniture => "Furniture and housing items",
        CleanupCategory.OutdatedMateria => "Outdated materia",
        CleanupCategory.CraftingMaterial => "Crafting materials",
        _ => category.ToString(),
    };

    public static string ShortLabel(CleanupCategory category) => category switch
    {
        CleanupCategory.Junk => "Junk",
        CleanupCategory.Seasonal => "Seasonal",
        CleanupCategory.OutdatedConsumable => "Outdated",
        CleanupCategory.InGlamour => "Glamour",
        CleanupCategory.UseOrSell => "Use/Sell",
        CleanupCategory.TradeIn => "Trade in",
        CleanupCategory.Furniture => "Furniture",
        CleanupCategory.OutdatedMateria => "Materia",
        CleanupCategory.CraftingMaterial => "Crafting",
        _ => category.ToString(),
    };

    public CategoryStyle Style(CleanupCategory category) =>
        Styles.FirstOrDefault(s => s.Category == category) ?? DefaultStyle(category);

    public void ResetStyles()
    {
        Styles = Enum.GetValues<CleanupCategory>().Select(DefaultStyle).ToList();
    }

    public void Migrate()
    {
        // One style per category, in category order; drop duplicates and add any that are missing.
        Styles = Enum.GetValues<CleanupCategory>()
            .Select(c => Styles.FirstOrDefault(s => s.Category == c) ?? DefaultStyle(c))
            .ToList();
        SparkleCount = Math.Clamp(SparkleCount, 0, 12);
    }

    public GlowSettings Glow => new() { Thickness = BorderThickness, Speed = EffectSpeed, SparkleCount = SparkleCount };

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
