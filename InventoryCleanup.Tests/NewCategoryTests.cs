using System.Numerics;
using InventoryCleanup;
using Lumina.Text.ReadOnly;
using Xunit;

namespace InventoryCleanup.Tests;

public class NewCategoryTests
{
    private static CleanupFlag? Categorize(ItemFacts item, CategorizerOptions? options = null) =>
        Categorizer.Categorize(item, new CategorizerContext { Options = options ?? new CategorizerOptions() });

    private static readonly ItemFacts Token = new()
    {
        Id = 1, Name = "Heavy Holoring", UiCategory = UiCategories.Miscellany, IsUntradable = true, IsShopCurrency = true,
    };

    [Fact]
    public void UntradableShopPaymentIsTradeIn()
    {
        Assert.Equal(CleanupCategory.TradeIn, Categorize(Token)?.Category);
    }

    [Fact]
    public void OldValuableTokenIsTradeIn()
    {
        var old = Token with { IsShopCurrency = false, SellPrice = Categorizer.TokenSellPrice };
        var flag = Categorize(old);
        Assert.Equal(CleanupCategory.TradeIn, flag?.Category);
        Assert.Contains("old exchange token", flag?.Reason);
    }

    [Theory]
    [InlineData(false, false)] // tradable: it's a material/currency people trade, not a token
    [InlineData(true, true)]
    public void TradeInNeedsUntradable(bool untradable, bool tradeIn)
    {
        Assert.Equal(tradeIn, Categorize(Token with { IsUntradable = untradable })?.Category == CleanupCategory.TradeIn);
    }

    [Fact]
    public void RecipeIngredientIsNotTradeIn()
    {
        Assert.NotEqual(CleanupCategory.TradeIn, Categorize(Token with { IsCraftingIngredient = true })?.Category);
    }

    [Theory]
    [InlineData(57u)] // furnishing
    [InlineData(64u)] // construction permit
    [InlineData(80u)] // rug
    [InlineData(95u)] // painting
    public void HousingItemsAreFurniture(uint category)
    {
        Assert.Equal(CleanupCategory.Furniture, Categorize(new ItemFacts { Id = 2, UiCategory = category, SellPrice = 10 })?.Category);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(11, true)]
    [InlineData(12, false)]
    [InlineData(0, false)]
    public void MateriaUpToXIIsOutdated(int grade, bool outdated)
    {
        var materia = new ItemFacts { Id = 3, UiCategory = UiCategories.Materia, MateriaGrade = grade, SellPrice = 100 };
        Assert.Equal(outdated, Categorize(materia)?.Category == CleanupCategory.OutdatedMateria);
    }

    [Fact]
    public void MateriaCutoffIsConfigurable()
    {
        var materia = new ItemFacts { Id = 3, UiCategory = UiCategories.Materia, MateriaGrade = 10 };
        Assert.Null(Categorize(materia, new CategorizerOptions { OutdatedMateriaMaxGrade = 9 }));
        Assert.Contains("Grade X ", Categorize(materia)?.Reason);
    }

    [Fact]
    public void RecipeMaterialIsCraftingMaterial()
    {
        var ore = new ItemFacts { Id = 4, UiCategory = UiCategories.Stone, SellPrice = 2, IsCraftingIngredient = true };
        Assert.Equal(CleanupCategory.CraftingMaterial, Categorize(ore)?.Category);
        Assert.Null(Categorize(ore with { IsCraftingIngredient = false, SellPrice = 0 }));
    }

    [Fact]
    public void FoodUsedInRecipesStaysFoodNotMaterial()
    {
        // Meals aren't in the material categories, so an outdated meal used in a recipe is still "outdated food".
        var meal = new ItemFacts
        {
            Id = 5, UiCategory = UiCategories.Meal, ItemLevel = 100, Consumable = ConsumableKind.CombatFood,
            IsCraftingIngredient = true, HasItemAction = true,
        };
        var flag = Categorizer.Categorize(meal, new CategorizerContext
        {
            NewestItemLevels = new Dictionary<ConsumableKind, int> { [ConsumableKind.CombatFood] = 770 },
        });
        Assert.Equal(CleanupCategory.OutdatedConsumable, flag?.Category);
    }

    [Fact]
    public void EveryCategoryIsInThePrecedenceList()
    {
        Assert.Equal(Enum.GetValues<CleanupCategory>().OrderBy(c => c), Categorizer.Precedence.OrderBy(c => c));
    }

    [Theory]
    [InlineData(11, "XI")]
    [InlineData(12, "XII")]
    [InlineData(4, "IV")]
    public void RomanNumerals(int number, string roman)
    {
        Assert.Equal(roman, Categorizer.Roman(number));
    }
}

public class TooltipTextTests
{
    private static readonly Vector4 Blue = new(0.25f, 0.55f, 1f, 1f);

    private static ReadOnlySeString Text(string text) => new(System.Text.Encoding.UTF8.GetBytes(text));

    [Fact]
    public void ReasonIsAddedOnceUnderTheDescription()
    {
        var withReason = TooltipText.AddReason(Text("One ring can be traded."), "Trade in", "Trade it in", Blue);
        Assert.NotNull(withReason);

        var text = new ReadOnlySeString(withReason).ExtractText();
        Assert.StartsWith("One ring can be traded.", text);
        Assert.EndsWith("Cleanup: Trade in - Trade it in", text);

        Assert.Null(TooltipText.AddReason(new ReadOnlySeString(withReason), "Trade in", "Trade it in", Blue));
    }

    [Fact]
    public void ReasonOnEmptyDescriptionHasNoBlankLines()
    {
        var text = new ReadOnlySeString(TooltipText.AddReason(Text(""), "Junk", "sells for 5 gil", Blue)!).ExtractText();
        Assert.Equal("Cleanup: Junk - sells for 5 gil", text);
    }

    [Theory]
    [InlineData("Heavy Holoring", "Heavy Holoring", true)]
    [InlineData("Heavy Holoring", "Heavy Holoring", true)] // HQ glyph after the name
    [InlineData("Heavy Holoblade", "Heavy Holoring", false)]
    [InlineData("", "Heavy Holoring", false)]
    [InlineData("Anything", "", false)]
    public void LooksChecksTheStart(string field, string expected, bool matches)
    {
        Assert.Equal(matches, TooltipText.Looks(Text(field), expected));
    }
}
