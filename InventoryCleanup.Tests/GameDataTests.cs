using InventoryCleanup;
using Lumina;
using Xunit;

namespace InventoryCleanup.Tests;

/// <summary>
/// Runs the item rules against the real game data on this PC, with items whose right answer is known.
/// Needs FFXIV installed; set FFXIV_SQPACK to the game's "game\sqpack" folder if it's not in the Steam default.
/// </summary>
public class GameDataFixture
{
    private const string SteamSqpack = @"C:\Program Files (x86)\Steam\steamapps\common\FINAL FANTASY XIV Online\game\sqpack";

    public GameDataFixture()
    {
        var path = Environment.GetEnvironmentVariable("FFXIV_SQPACK") ?? SteamSqpack;
        if (!Directory.Exists(path))
            throw new InvalidOperationException($"Game data not found at {path}. Set FFXIV_SQPACK.");

        var data = new GameData(path, new LuminaOptions { PanicOnSheetChecksumMismatch = false });
        Facts = ItemFactsBuilder.Build(data.Excel);
        Newest = Categorizer.NewestItemLevels(Facts.Values);
        ByName = Facts.Values.GroupBy(f => f.Name).ToDictionary(g => g.Key, g => g.First());
    }

    public Dictionary<uint, ItemFacts> Facts { get; }
    public Dictionary<ConsumableKind, int> Newest { get; }
    public Dictionary<string, ItemFacts> ByName { get; }
}

public class GameDataTests : IClassFixture<GameDataFixture>
{
    private readonly GameDataFixture data;

    public GameDataTests(GameDataFixture data)
    {
        this.data = data;
    }

    private CleanupFlag? Categorize(string name, IReadOnlySet<uint>? festivals = null) =>
        Categorizer.Categorize(data.ByName[name], new CategorizerContext
        {
            NewestItemLevels = data.Newest,
            ActiveFestivals = festivals ?? new HashSet<uint>(),
        });

    [Fact]
    public void ReadsAllItems()
    {
        Assert.True(data.Facts.Count > 40000, $"only {data.Facts.Count} items");
    }

    [Theory]
    [InlineData("Extravagant Salvaged Ring")] // submarine salvage, exists to be sold
    [InlineData("Rowena's Token (Poetics)")] // obsolete currency
    [InlineData("Maple Plank")] // no longer used in any recipe
    public void KnownJunkIsJunk(string name)
    {
        Assert.Equal(CleanupCategory.Junk, Categorize(name)?.Category);
    }

    [Theory]
    [InlineData("Bomb Ash")] // crafting material
    [InlineData("Earth Shard")] // crystal
    [InlineData("Timeworn Wyvernskin Map")] // treasure map
    [InlineData("Grade 4 Skybuilders' Truespring Water")] // Skybuilders' inspection
    [InlineData("Grade 2 Wheel of Observation")] // Aetherial Wheel
    [InlineData("Tarnished Gordian Chain")] // raid exchange token
    [InlineData("Forgotten Fragment of Care")] // Bozja
    [InlineData("Allagan Tomestone of Poetics")] // currency
    public void UsefulItemsAreNotJunk(string name)
    {
        Assert.False(Categorizer.IsJunk(data.ByName[name]), $"{name} was called junk");
    }

    [Fact]
    public void JunkIsASmallShareOfTheGame()
    {
        var junk = data.Facts.Values.Count(Categorizer.IsJunk);
        Assert.InRange(junk, 50, 600);
    }

    [Fact]
    public void ConsumableKindsAreRecognised()
    {
        Assert.Equal(ConsumableKind.CombatFood, data.ByName["Nachos"].Consumable);
        Assert.Equal(ConsumableKind.StatPotion, data.ByName["Grade 4 Gemdraught of Strength"].Consumable);
        Assert.Equal(ConsumableKind.CraftingPotion, data.ByName["Cunning Craftsman's Tisane"].Consumable);
        Assert.Equal(ConsumableKind.CraftingFood, data.ByName["All i Pebre"].Consumable);
        Assert.Equal(ConsumableKind.GatheringFood, data.ByName["Goldentail Pie"].Consumable);
        Assert.Equal(ConsumableKind.None, data.ByName["Bomb Ash"].Consumable);
    }

    [Fact]
    public void NewestConsumablesAreNotOutdatedButOldOnesAre()
    {
        Assert.Null(Categorize("Grade 4 Gemdraught of Strength"));
        Assert.Null(Categorize("Cunning Craftsman's Tisane"));
        Assert.Equal(CleanupCategory.OutdatedConsumable, Categorize("Grade 1 Gemdraught of Strength")?.Category);
        Assert.Equal(CleanupCategory.OutdatedConsumable, Categorize("Boiled Egg")?.Category);
    }

    [Fact]
    public void SeasonalItemsTiedToAShopFollowTheirEvent()
    {
        var confetti = data.ByName["Peach Confetti"];
        Assert.NotEmpty(confetti.Festivals);
        Assert.Equal(CleanupCategory.Seasonal, Categorize("Peach Confetti")?.Category);
        Assert.Null(Categorize("Peach Confetti", new HashSet<uint>(confetti.Festivals)));
    }

    [Theory]
    [InlineData("Heavy Holoring", CleanupCategory.TradeIn)] // from Vik's screenshot
    [InlineData("Tarnished Gordian Chain", CleanupCategory.TradeIn)]
    [InlineData("Savage Aim Materia XI", CleanupCategory.OutdatedMateria)]
    [InlineData("Bomb Ash", CleanupCategory.CraftingMaterial)]
    public void NewCategoriesOnRealItems(string name, CleanupCategory expected)
    {
        Assert.Equal(expected, Categorize(name)?.Category);
    }

    [Fact]
    public void NewestMateriaIsNotOutdated()
    {
        Assert.Equal(12, data.ByName["Savage Aim Materia XII"].MateriaGrade);
        Assert.Null(Categorize("Savage Aim Materia XII"));
    }

    [Fact]
    public void FurnishingsAreFurniture()
    {
        var furnishing = data.Facts.Values.First(f => f.UiCategory == UiCategories.Furnishing);
        Assert.Equal(CleanupCategory.Furniture, Categorize(furnishing.Name)?.Category);
    }

    [Fact]
    public void SeasonalCategoryIsFound()
    {
        Assert.Equal(UiCategories.SeasonalMiscellany, data.ByName["Faire Voucher"].UiCategory);
        Assert.Equal(CleanupCategory.Seasonal, Categorize("Faire Voucher")?.Category);
    }
}
