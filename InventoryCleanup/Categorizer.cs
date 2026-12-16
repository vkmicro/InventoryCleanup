using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryCleanup;

/// <summary>The cleanup categories, numbered in the order Vik asked for them.</summary>
public enum CleanupCategory
{
    Junk = 1,
    Seasonal = 2,
    OutdatedConsumable = 3,
    InGlamour = 4,
    UseOrSell = 5,
    TradeIn = 6,
    Furniture = 7,
    OutdatedMateria = 8,
    CraftingMaterial = 9,
}

public enum UnlockStatus
{
    NotUnlockable = 0,
    Unlocked = 1,
    NotUnlocked = 2,
}

public readonly record struct CleanupFlag(CleanupCategory Category, string Reason);

public sealed class CategorizerOptions
{
    public HashSet<CleanupCategory> Enabled { get; init; } = [.. Enum.GetValues<CleanupCategory>()];

    /// <summary>Food and potions this many item levels below the newest of the same kind are outdated.</summary>
    public int ConsumableItemLevelGap { get; init; } = Categorizer.DefaultConsumableItemLevelGap;

    /// <summary>Also flag unlock items (minions, emotes, cards...) you haven't learned yet, as "use it".</summary>
    public bool IncludeUnlearnedUnlocks { get; init; } = true;

    /// <summary>
    /// Seasonal items whose event can't be identified are held back while any seasonal event is running,
    /// so you don't throw away this year's vouchers.
    /// </summary>
    public bool HoldUnknownSeasonalDuringEvents { get; init; } = true;

    /// <summary>Materia of this grade or lower is outdated (11 = XI).</summary>
    public int OutdatedMateriaMaxGrade { get; init; } = Categorizer.DefaultOutdatedMateriaMaxGrade;
}

public sealed class CategorizerContext
{
    public IReadOnlySet<uint> DresserItems { get; init; } = new HashSet<uint>();
    public IReadOnlySet<uint> ArmoireItems { get; init; } = new HashSet<uint>();
    public IReadOnlySet<uint> ActiveFestivals { get; init; } = new HashSet<uint>();
    public Func<uint, UnlockStatus> Unlock { get; init; } = _ => UnlockStatus.NotUnlockable;
    public IReadOnlyDictionary<ConsumableKind, int> NewestItemLevels { get; init; } = new Dictionary<ConsumableKind, int>();
    public IReadOnlySet<uint> Ignored { get; init; } = new HashSet<uint>();
    public IReadOnlySet<uint> ForcedJunk { get; init; } = new HashSet<uint>();
    public CategorizerOptions Options { get; init; } = new();
}

public static class Categorizer
{
    public const int DefaultConsumableItemLevelGap = 50;
    public const int DefaultOutdatedMateriaMaxGrade = 11;

    /// <summary>When an item fits several categories, the first match in this order wins.</summary>
    public static readonly IReadOnlyList<CleanupCategory> Precedence =
    [
        CleanupCategory.InGlamour,
        CleanupCategory.UseOrSell,
        CleanupCategory.Seasonal,
        CleanupCategory.TradeIn,
        CleanupCategory.OutdatedConsumable,
        CleanupCategory.OutdatedMateria,
        CleanupCategory.Furniture,
        CleanupCategory.CraftingMaterial,
        CleanupCategory.Junk,
    ];

    public static CleanupFlag? Categorize(ItemFacts item, CategorizerContext context)
    {
        if (context.Ignored.Contains(item.Id))
            return null;
        if (context.ForcedJunk.Contains(item.Id))
            return new CleanupFlag(CleanupCategory.Junk, "You marked this as junk");

        foreach (var category in Precedence)
        {
            if (!context.Options.Enabled.Contains(category))
                continue;

            var flag = category switch
            {
                CleanupCategory.InGlamour => CheckGlamour(item, context),
                CleanupCategory.UseOrSell => CheckUnlock(item, context),
                CleanupCategory.Seasonal => CheckSeasonal(item, context),
                CleanupCategory.TradeIn => CheckTradeIn(item),
                CleanupCategory.OutdatedConsumable => CheckConsumable(item, context),
                CleanupCategory.OutdatedMateria => CheckMateria(item, context),
                CleanupCategory.Furniture => UiCategories.Furniture.Contains(item.UiCategory)
                    ? new CleanupFlag(CleanupCategory.Furniture, "Furniture: place it, store it in your house, or sell it")
                    : null,
                CleanupCategory.CraftingMaterial => IsCraftingMaterial(item)
                    ? new CleanupFlag(CleanupCategory.CraftingMaterial, "Crafting material")
                    : null,
                CleanupCategory.Junk => CheckJunk(item),
                _ => null,
            };
            if (flag != null)
                return flag;
        }

        return null;
    }

    /// <summary>The highest item level per consumable kind. Item level 1 items (content-only potions) are skipped.</summary>
    public static Dictionary<ConsumableKind, int> NewestItemLevels(IEnumerable<ItemFacts> items)
    {
        return items
            .Where(i => i.Consumable != ConsumableKind.None && i.ItemLevel > 1)
            .GroupBy(i => i.Consumable)
            .ToDictionary(g => g.Key, g => g.Max(i => i.ItemLevel));
    }

    private static CleanupFlag? CheckGlamour(ItemFacts item, CategorizerContext context)
    {
        if (!item.IsEquippable)
            return null;
        if (context.DresserItems.Contains(item.Id))
            return new CleanupFlag(CleanupCategory.InGlamour, "A copy is already in your glamour dresser");
        if (context.ArmoireItems.Contains(item.Id))
            return new CleanupFlag(CleanupCategory.InGlamour, "Already stored in your armoire");
        return null;
    }

    private static CleanupFlag? CheckUnlock(ItemFacts item, CategorizerContext context)
    {
        return context.Unlock(item.Id) switch
        {
            UnlockStatus.Unlocked => new CleanupFlag(CleanupCategory.UseOrSell,
                item.SellPrice > 0 || !item.IsUntradable ? "Already learned: sell or discard" : "Already learned: discard"),
            UnlockStatus.NotUnlocked when context.Options.IncludeUnlearnedUnlocks =>
                new CleanupFlag(CleanupCategory.UseOrSell, "Not learned yet: use it to free the slot (or sell it)"),
            _ => null,
        };
    }

    private static CleanupFlag? CheckSeasonal(ItemFacts item, CategorizerContext context)
    {
        if (item.UiCategory != UiCategories.SeasonalMiscellany)
            return null;

        if (item.Festivals.Count > 0)
        {
            return item.Festivals.Any(context.ActiveFestivals.Contains)
                ? null
                : new CleanupFlag(CleanupCategory.Seasonal, "From a seasonal event that has ended");
        }

        if (context.Options.HoldUnknownSeasonalDuringEvents && context.ActiveFestivals.Count > 0)
            return null;
        return new CleanupFlag(CleanupCategory.Seasonal, "Seasonal event item from a past event");
    }

    private static CleanupFlag? CheckTradeIn(ItemFacts item)
    {
        if (!item.IsUntradable || item.IsCraftingIngredient
            || item.UiCategory is not (UiCategories.Miscellany or UiCategories.Other))
            return null;
        if (item.IsShopCurrency)
            return new CleanupFlag(CleanupCategory.TradeIn, "Trade it in at an exchange shop for something");
        if (item.UiCategory == UiCategories.Miscellany && item.SellPrice >= TokenSellPrice)
            return new CleanupFlag(CleanupCategory.TradeIn, "Probably an old exchange token: trade it in if you still can");
        return null;
    }

    private static CleanupFlag? CheckMateria(ItemFacts item, CategorizerContext context)
    {
        if (item.MateriaGrade <= 0 || item.MateriaGrade > context.Options.OutdatedMateriaMaxGrade)
            return null;
        return new CleanupFlag(CleanupCategory.OutdatedMateria, $"Grade {Roman(item.MateriaGrade)} materia: sell it or transmute it");
    }

    /// <summary>A material some recipe uses.</summary>
    public static bool IsCraftingMaterial(ItemFacts item) =>
        item.IsCraftingIngredient && !item.IsEquippable && UiCategories.CraftingMaterial.Contains(item.UiCategory);

    public static string Roman(int number)
    {
        string[] numerals = ["", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII", "XIII", "XIV", "XV", "XVI"];
        return number >= 0 && number < numerals.Length ? numerals[number] : number.ToString();
    }

    private static CleanupFlag? CheckConsumable(ItemFacts item, CategorizerContext context)
    {
        if (item.Consumable == ConsumableKind.None || item.ItemLevel <= 1)
            return null;
        if (!context.NewestItemLevels.TryGetValue(item.Consumable, out var newest))
            return null;

        var gap = newest - item.ItemLevel;
        if (gap < context.Options.ConsumableItemLevelGap)
            return null;
        return new CleanupFlag(CleanupCategory.OutdatedConsumable,
            $"Item level {item.ItemLevel}, newest {KindLabel(item.Consumable)} is {newest}");
    }

    private static CleanupFlag? CheckJunk(ItemFacts item)
    {
        if (!IsJunk(item))
            return null;
        return new CleanupFlag(CleanupCategory.Junk, $"Not used for anything: sells for {item.SellPrice} gil");
    }

    /// <summary>Untradable miscellany worth this much is most likely an old raid/exchange token, so it's kept.</summary>
    public const uint TokenSellPrice = 100;

    /// <summary>Sellable, and not equippable, usable, craftable with, spendable or turned in anywhere.</summary>
    public static bool IsJunk(ItemFacts item)
    {
        return item.SellPrice > 0
            && UiCategories.JunkEligible.Contains(item.UiCategory)
            && !(item.IsUntradable && item.UiCategory == UiCategories.Miscellany && item.SellPrice >= TokenSellPrice)
            && !item.IsEquippable
            && !item.HasItemAction
            && !item.IsIndisposable
            && !item.IsCraftingIngredient
            && !item.IsShopCurrency
            && !item.IsTurnIn
            && !item.CanDesynth
            && !item.CanReduce;
    }

    public static string KindLabel(ConsumableKind kind) => kind switch
    {
        ConsumableKind.CombatFood => "combat food",
        ConsumableKind.CraftingFood => "crafting food",
        ConsumableKind.GatheringFood => "gathering food",
        ConsumableKind.StatPotion => "stat potion",
        ConsumableKind.CraftingPotion => "crafting potion",
        ConsumableKind.GatheringPotion => "gathering potion",
        ConsumableKind.OtherMedicine => "medicine",
        _ => "item",
    };
}
