using InventoryCleanup;
using Xunit;

namespace InventoryCleanup.Tests;

public class CategorizerTests
{
    private static readonly ItemFacts JunkItem = new()
    {
        Id = 1, Name = "Rusty Thing", UiCategory = UiCategories.Miscellany, SellPrice = 5,
    };

    private static readonly ItemFacts Gear = new()
    {
        Id = 2, Name = "Hat", UiCategory = 34, SellPrice = 50, IsEquippable = true,
    };

    private static readonly ItemFacts SeasonalItem = new()
    {
        Id = 3, Name = "Event Voucher", UiCategory = UiCategories.SeasonalMiscellany, Festivals = [10u],
    };

    private static readonly ItemFacts SeasonalUnknown = new()
    {
        Id = 4, Name = "Old Egg", UiCategory = UiCategories.SeasonalMiscellany,
    };

    private static ItemFacts Food(uint id, int ilvl, ConsumableKind kind = ConsumableKind.CombatFood) => new()
    {
        Id = id, Name = $"Food {ilvl}", UiCategory = UiCategories.Meal, ItemLevel = ilvl, SellPrice = 30,
        HasItemAction = true, Consumable = kind,
    };

    private static CategorizerContext Context(
        CategorizerOptions? options = null, HashSet<uint>? dresser = null, HashSet<uint>? armoire = null,
        HashSet<uint>? festivals = null, Func<uint, UnlockStatus>? unlock = null,
        HashSet<uint>? ignored = null, HashSet<uint>? forcedJunk = null) => new()
    {
        Options = options ?? new CategorizerOptions(),
        DresserItems = dresser ?? [],
        ArmoireItems = armoire ?? [],
        ActiveFestivals = festivals ?? [],
        Unlock = unlock ?? (_ => UnlockStatus.NotUnlockable),
        Ignored = ignored ?? [],
        ForcedJunk = forcedJunk ?? [],
        NewestItemLevels = new Dictionary<ConsumableKind, int>
        {
            [ConsumableKind.CombatFood] = 770,
            [ConsumableKind.CraftingFood] = 750,
        },
    };

    [Fact]
    public void PlainSellableMiscellanyIsJunk()
    {
        Assert.Equal(CleanupCategory.Junk, Categorizer.Categorize(JunkItem, Context())?.Category);
    }

    [Theory]
    [InlineData("IsCraftingIngredient")]
    [InlineData("IsShopCurrency")]
    [InlineData("IsTurnIn")]
    [InlineData("CanDesynth")]
    [InlineData("CanReduce")]
    [InlineData("HasItemAction")]
    [InlineData("IsIndisposable")]
    [InlineData("IsEquippable")]
    public void ItemsWithAUseAreNotJunk(string property)
    {
        var item = property switch
        {
            "IsCraftingIngredient" => JunkItem with { IsCraftingIngredient = true },
            "IsShopCurrency" => JunkItem with { IsShopCurrency = true },
            "IsTurnIn" => JunkItem with { IsTurnIn = true },
            "CanDesynth" => JunkItem with { CanDesynth = true },
            "CanReduce" => JunkItem with { CanReduce = true },
            "HasItemAction" => JunkItem with { HasItemAction = true },
            "IsIndisposable" => JunkItem with { IsIndisposable = true },
            "IsEquippable" => JunkItem with { IsEquippable = true },
            _ => throw new ArgumentException(property),
        };
        Assert.False(Categorizer.IsJunk(item));
    }

    [Fact]
    public void UnsellableItemIsNotJunk()
    {
        Assert.False(Categorizer.IsJunk(JunkItem with { SellPrice = 0 }));
    }

    [Fact]
    public void CategoriesOutsideTheJunkListAreNeverJunk()
    {
        const uint materia = 58;
        Assert.False(Categorizer.IsJunk(JunkItem with { UiCategory = materia }));
    }

    [Fact]
    public void ValuableUntradableMiscellanyIsTreatedAsAnExchangeToken()
    {
        var token = JunkItem with { IsUntradable = true, SellPrice = Categorizer.TokenSellPrice };
        Assert.False(Categorizer.IsJunk(token));
        Assert.True(Categorizer.IsJunk(token with { SellPrice = Categorizer.TokenSellPrice - 1 }));
        Assert.True(Categorizer.IsJunk(token with { IsUntradable = false }), "tradable salvage that sells high is still junk");
    }

    [Fact]
    public void GearInDresserIsFlaggedAsGlamour()
    {
        var flag = Categorizer.Categorize(Gear, Context(dresser: [Gear.Id]));
        Assert.Equal(CleanupCategory.InGlamour, flag?.Category);
        Assert.Contains("dresser", flag?.Reason);
    }

    [Fact]
    public void GearInArmoireIsFlaggedAsGlamour()
    {
        var flag = Categorizer.Categorize(Gear, Context(armoire: [Gear.Id]));
        Assert.Equal(CleanupCategory.InGlamour, flag?.Category);
        Assert.Contains("armoire", flag?.Reason);
    }

    [Fact]
    public void GearNotStoredIsNotFlagged()
    {
        Assert.Null(Categorizer.Categorize(Gear, Context(dresser: [999u])));
    }

    [Fact]
    public void NonGearInDresserListIsIgnored()
    {
        // Only equippable items can be glamour duplicates.
        Assert.NotEqual(CleanupCategory.InGlamour, Categorizer.Categorize(JunkItem, Context(dresser: [JunkItem.Id]))?.Category);
    }

    [Fact]
    public void SeasonalItemFromEndedEventIsFlagged()
    {
        Assert.Equal(CleanupCategory.Seasonal, Categorizer.Categorize(SeasonalItem, Context(festivals: [99u]))?.Category);
    }

    [Fact]
    public void SeasonalItemWhileItsEventRunsIsNotFlagged()
    {
        Assert.Null(Categorizer.Categorize(SeasonalItem, Context(festivals: [10u])));
    }

    [Fact]
    public void UnknownSeasonalItemIsHeldWhileAnyEventRuns()
    {
        Assert.Null(Categorizer.Categorize(SeasonalUnknown, Context(festivals: [10u])));
        Assert.Equal(CleanupCategory.Seasonal, Categorizer.Categorize(SeasonalUnknown, Context())?.Category);

        var noHold = new CategorizerOptions { HoldUnknownSeasonalDuringEvents = false };
        Assert.Equal(CleanupCategory.Seasonal, Categorizer.Categorize(SeasonalUnknown, Context(noHold, festivals: [10u]))?.Category);
    }

    [Theory]
    [InlineData(770, false)]
    [InlineData(721, false)]
    [InlineData(720, true)]
    [InlineData(640, true)]
    [InlineData(1, false)]
    public void FoodIsOutdatedWhenFarBelowTheNewest(int ilvl, bool outdated)
    {
        var flag = Categorizer.Categorize(Food(10, ilvl), Context());
        Assert.Equal(outdated, flag?.Category == CleanupCategory.OutdatedConsumable);
    }

    [Fact]
    public void ConsumablesAreComparedWithinTheirKind()
    {
        // 710 crafting food is only 40 below the newest crafting food (750), even though combat food is at 770.
        Assert.Null(Categorizer.Categorize(Food(11, 710, ConsumableKind.CraftingFood), Context()));
        Assert.NotNull(Categorizer.Categorize(Food(12, 700, ConsumableKind.CraftingFood), Context()));
    }

    [Fact]
    public void ConsumableGapIsConfigurable()
    {
        var wide = new CategorizerOptions { ConsumableItemLevelGap = 200 };
        Assert.Null(Categorizer.Categorize(Food(10, 640), Context(wide)));
    }

    [Fact]
    public void ConsumableOfUnknownKindNewestIsNotFlagged()
    {
        Assert.Null(Categorizer.Categorize(Food(13, 100, ConsumableKind.GatheringFood), Context()));
    }

    [Fact]
    public void LearnedUnlockItemIsUseOrSell()
    {
        var minion = JunkItem with { Id = 20, HasItemAction = true };
        var flag = Categorizer.Categorize(minion, Context(unlock: _ => UnlockStatus.Unlocked));
        Assert.Equal(CleanupCategory.UseOrSell, flag?.Category);
        Assert.Contains("Already learned", flag?.Reason);
    }

    [Fact]
    public void UnlearnedUnlockItemCanBeLeftOut()
    {
        var minion = JunkItem with { Id = 20, HasItemAction = true };
        Assert.Equal(CleanupCategory.UseOrSell, Categorizer.Categorize(minion, Context(unlock: _ => UnlockStatus.NotUnlocked))?.Category);

        var options = new CategorizerOptions { IncludeUnlearnedUnlocks = false };
        Assert.Null(Categorizer.Categorize(minion, Context(options, unlock: _ => UnlockStatus.NotUnlocked)));
    }

    [Fact]
    public void UnlockBeatsSeasonal()
    {
        // e.g. a Ballroom Etiquette emote from an event: "use it" is the useful advice.
        var emote = SeasonalUnknown with { HasItemAction = true };
        Assert.Equal(CleanupCategory.UseOrSell, Categorizer.Categorize(emote, Context(unlock: _ => UnlockStatus.NotUnlocked))?.Category);
    }

    [Fact]
    public void GlamourBeatsEverythingElse()
    {
        var gearThatUnlocks = Gear with { HasItemAction = true };
        Assert.Equal(CleanupCategory.InGlamour,
            Categorizer.Categorize(gearThatUnlocks, Context(dresser: [Gear.Id], unlock: _ => UnlockStatus.Unlocked))?.Category);
    }

    [Fact]
    public void DisabledCategoryFallsThroughToTheNext()
    {
        var emote = SeasonalUnknown with { HasItemAction = true };
        var options = new CategorizerOptions { Enabled = [CleanupCategory.Seasonal] };
        Assert.Equal(CleanupCategory.Seasonal, Categorizer.Categorize(emote, Context(options, unlock: _ => UnlockStatus.Unlocked))?.Category);

        var none = new CategorizerOptions { Enabled = [] };
        Assert.Null(Categorizer.Categorize(JunkItem, Context(none)));
    }

    [Fact]
    public void IgnoredItemIsNeverFlagged()
    {
        Assert.Null(Categorizer.Categorize(JunkItem, Context(ignored: [JunkItem.Id], forcedJunk: [JunkItem.Id])));
    }

    [Fact]
    public void ForcedJunkWinsOverRules()
    {
        var flag = Categorizer.Categorize(Gear, Context(forcedJunk: [Gear.Id], dresser: [Gear.Id]));
        Assert.Equal(CleanupCategory.Junk, flag?.Category);
    }

    [Fact]
    public void NewestItemLevelsSkipsItemLevelOne()
    {
        var newest = Categorizer.NewestItemLevels([Food(1, 1), Food(2, 500), Food(3, 600), JunkItem]);
        Assert.Equal(600, newest[ConsumableKind.CombatFood]);
        Assert.Single(newest);
    }
}
