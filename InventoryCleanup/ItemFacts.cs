using System.Collections.Generic;
using System.Linq;

namespace InventoryCleanup;

/// <summary>What a consumable does, used to compare it only against newer items of the same kind.</summary>
public enum ConsumableKind
{
    None = 0,
    CombatFood = 1,
    CraftingFood = 2,
    GatheringFood = 3,
    StatPotion = 4,
    CraftingPotion = 5,
    GatheringPotion = 6,
    OtherMedicine = 7,
}

/// <summary>
/// Everything the categorizer needs to know about one item, copied out of the game data sheets.
/// Plain data with no Dalamud or Lumina types so it can be tested outside the game.
/// </summary>
public sealed record ItemFacts
{
    public uint Id { get; init; }
    public string Name { get; init; } = "";
    public uint UiCategory { get; init; }
    public uint Icon { get; init; }
    public int ItemLevel { get; init; }
    public uint SellPrice { get; init; }

    public bool IsEquippable { get; init; }
    public bool HasItemAction { get; init; }
    public bool IsUntradable { get; init; }
    public bool IsIndisposable { get; init; }
    public bool CanDesynth { get; init; }
    public bool CanReduce { get; init; }

    // Used somewhere else in the game: crafting, as a shop currency, or as a turn-in.
    public bool IsCraftingIngredient { get; init; }
    public bool IsShopCurrency { get; init; }
    public bool IsTurnIn { get; init; }

    public ConsumableKind Consumable { get; init; }

    /// <summary>Materia grade (1 = I ... 12 = XII), or 0 when the item isn't materia.</summary>
    public int MateriaGrade { get; init; }

    // Seasonal-event shops (Festival ids) that sell this item or take it as payment.
    public IReadOnlyCollection<uint> Festivals { get; init; } = [];
}

/// <summary>Item UI category ids (ItemUICategory sheet) the categorizer cares about.</summary>
public static class UiCategories
{
    public const uint Medicine = 44;
    public const uint Ingredient = 45;
    public const uint Meal = 46;
    public const uint Seafood = 47;
    public const uint Stone = 48;
    public const uint Metal = 49;
    public const uint Lumber = 50;
    public const uint Cloth = 51;
    public const uint Leather = 52;
    public const uint Bone = 53;
    public const uint Reagent = 54;
    public const uint Dye = 55;
    public const uint Part = 56;
    public const uint Furnishing = 57;
    public const uint Materia = 58;
    public const uint Catalyst = 60;
    public const uint Miscellany = 61;
    public const uint Other = 63;
    public const uint SeasonalMiscellany = 85;
    public const uint Painting = 95;

    /// <summary>
    /// Categories where "only good for selling" makes sense. Everything else (materia, crystals, dyes,
    /// housing, minions, cards, currencies, airship parts...) is never called junk.
    /// </summary>
    public static readonly IReadOnlySet<uint> JunkEligible = new HashSet<uint>
    {
        Ingredient, Seafood, Stone, Metal, Lumber, Cloth, Leather, Bone, Reagent, Part, Miscellany, Other,
    };

    /// <summary>Categories whose items count as crafting materials when a recipe uses them.</summary>
    public static readonly IReadOnlySet<uint> CraftingMaterial = new HashSet<uint>(JunkEligible) { Dye, Catalyst };

    /// <summary>Furnishings, housing exterior/interior parts (64-80) and paintings.</summary>
    public static readonly IReadOnlySet<uint> Furniture = new HashSet<uint>(
        new[] { Furnishing, Painting }.Concat(Enumerable.Range(64, 17).Select(i => (uint)i)));
}
