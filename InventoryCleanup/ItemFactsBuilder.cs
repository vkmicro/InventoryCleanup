using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace InventoryCleanup;

/// <summary>
/// Reads the game's data sheets once and builds <see cref="ItemFacts"/> for every item.
/// Uses only Lumina, so the tests can run it against the real game files outside the game.
/// </summary>
public static class ItemFactsBuilder
{
    // BaseParam sheet ids.
    private const uint Strength = 1, Dexterity = 2, Vitality = 3, Intelligence = 4, Mind = 5;
    private const uint Gp = 10, Cp = 11, Craftsmanship = 70, Control = 71, Gathering = 72, Perception = 73;

    public static Dictionary<uint, ItemFacts> Build(ExcelModule excel)
    {
        var ingredients = new HashSet<uint>();
        foreach (var recipe in excel.GetSheet<Recipe>())
        {
            foreach (var ingredient in recipe.Ingredient)
                ingredients.Add(ingredient.RowId);
        }

        var currencies = new HashSet<uint>();
        var festivals = new Dictionary<uint, HashSet<uint>>();
        foreach (var shop in excel.GetSheet<SpecialShop>())
        {
            var festival = shop.RequiredFestival.RowId;
            foreach (var entry in shop.Item)
            {
                foreach (var cost in entry.ItemCosts)
                {
                    currencies.Add(cost.ItemCost.RowId);
                    if (festival != 0)
                        AddFestival(festivals, cost.ItemCost.RowId, festival);
                }

                if (festival == 0)
                    continue;
                foreach (var receive in entry.ReceiveItems)
                    AddFestival(festivals, receive.Item.RowId, festival);
            }
        }

        var turnIns = new HashSet<uint>();
        foreach (var duty in excel.GetSheet<GCSupplyDuty>())
        {
            foreach (var data in duty.SupplyData)
            {
                foreach (var item in data.Item)
                    turnIns.Add(item.RowId);
            }
        }

        foreach (var leve in excel.GetSheet<CraftLeve>())
        {
            foreach (var item in leve.Item)
                turnIns.Add(item.RowId);
        }

        foreach (var supply in excel.GetSheet<CompanyCraftSupplyItem>())
            turnIns.Add(supply.Item.RowId);
        foreach (var supply in excel.GetSheet<HWDCrafterSupply>())
        {
            foreach (var param in supply.HWDCrafterSupplyParams)
                turnIns.Add(param.ItemTradeIn.RowId);
        }

        foreach (var sheet in UseSheets)
            CollectItemRefs(excel, sheet, turnIns);

        // Skybuilders' inspection points at gathering/fishing rows instead of items.
        foreach (var inspection in excel.GetSheet<HWDGathererInspection>())
        {
            foreach (var data in inspection.HWDGathererInspectionData)
            {
                if (data.RequiredItem.ValueNullable is { } gathering)
                    turnIns.Add(gathering.Item.RowId);
                if (data.FishParameter.ValueNullable is { } fish)
                    turnIns.Add(fish.Item.RowId);
            }
        }

        // Row 0 of these sets is "nothing".
        ingredients.Remove(0);
        currencies.Remove(0);
        turnIns.Remove(0);

        var materiaGrades = new Dictionary<uint, int>();
        foreach (var materia in excel.GetSheet<Materia>())
        {
            for (var grade = 0; grade < materia.Item.Count; grade++)
            {
                if (materia.Item[grade].RowId != 0)
                    materiaGrades[materia.Item[grade].RowId] = grade + 1;
            }
        }

        var foods = excel.GetSheet<ItemFood>();
        var result = new Dictionary<uint, ItemFacts>();
        foreach (var item in excel.GetSheet<Item>())
        {
            var name = item.Name.ToString();
            if (name.Length == 0)
                continue;

            result[item.RowId] = new ItemFacts
            {
                Id = item.RowId,
                Name = name,
                UiCategory = item.ItemUICategory.RowId,
                Icon = item.Icon,
                ItemLevel = (int)item.LevelItem.RowId,
                SellPrice = item.PriceLow,
                IsEquippable = item.EquipSlotCategory.RowId != 0,
                HasItemAction = item.ItemAction.RowId != 0,
                IsUntradable = item.IsUntradable,
                IsIndisposable = item.IsIndisposable,
                CanDesynth = item.Desynth > 0,
                CanReduce = item.AetherialReduce > 0,
                IsCraftingIngredient = ingredients.Contains(item.RowId),
                IsShopCurrency = currencies.Contains(item.RowId),
                IsTurnIn = turnIns.Contains(item.RowId),
                Consumable = GetConsumableKind(item, foods),
                MateriaGrade = materiaGrades.GetValueOrDefault(item.RowId),
                Festivals = festivals.TryGetValue(item.RowId, out var set) ? set : [],
            };
        }

        return result;
    }

    /// <summary>
    /// Sheets where an item gets used up, traded in or put to use (bait, chocobo food, maps, tribal and
    /// relic turn-ins, Eureka/Bozja, Island Sanctuary...). Any item one of them mentions is never junk.
    /// Rewards listed alongside get counted too, which only errs on the side of not flagging.
    /// </summary>
    private static readonly Type[] UseSheets =
    [
        typeof(AetherialWheel), typeof(AnimaWeapon5TradeItem), typeof(AnimaWeaponItem), typeof(AquariumFish), typeof(BankaCraftWorksSupply),
        typeof(BeastRankBonus), typeof(BuddyItem), typeof(CollectablesShopItem), typeof(DailySupplyItem),
        typeof(DeepDungeonHardModeItem), typeof(DisposalShopItem), typeof(EurekaMagiciteItem), typeof(FishingBaitParameter),
        typeof(GardeningSeed), typeof(HugeCraftworksNpc), typeof(HWDGathererInspection), typeof(LotteryExchangeShop),
        typeof(MandervilleWeaponEnhance), typeof(MJIItemPouch), typeof(QuestClassJobSupply), typeof(RacingChocoboItem),
        typeof(RelicItem), typeof(SatisfactionSupply), typeof(SharlayanCraftWorksSupply), typeof(TomestonesItem),
        typeof(TreasureHuntRank), typeof(VaseFlower), typeof(WKSItemInfo),
    ];

    private static void CollectItemRefs(ExcelModule excel, Type rowType, HashSet<uint> into)
    {
        var isSubrow = rowType.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IExcelSubrow<>));
        var method = typeof(ExcelModule).GetMethod(isSubrow ? nameof(ExcelModule.GetSubrowSheet) : nameof(ExcelModule.GetSheet))!
            .MakeGenericMethod(rowType);
        if (method.Invoke(excel, [null, null]) is not IEnumerable sheet)
            return;

        foreach (var row in sheet)
        {
            if (isSubrow && row is IEnumerable subrows)
            {
                foreach (var subrow in subrows)
                    WalkItemRefs(subrow, into, 0);
            }
            else if (row != null)
            {
                WalkItemRefs(row, into, 0);
            }
        }
    }

    /// <summary>Finds every RowRef&lt;Item&gt; in a row, including inside collections and nested structs.</summary>
    private static void WalkItemRefs(object value, HashSet<uint> into, int depth)
    {
        if (value is RowRef<Item> itemRef)
        {
            into.Add(itemRef.RowId);
            return;
        }

        if (depth > 3)
            return;

        foreach (var property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var type = property.PropertyType;
            if (property.GetIndexParameters().Length > 0 || !type.IsValueType || type.Namespace is not ("Lumina.Excel" or "Lumina.Excel.Sheets"))
                continue;
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(RowRef<>) && type != typeof(RowRef<Item>))
                continue;

            var child = property.GetValue(value);
            if (child is RowRef<Item> childRef)
                into.Add(childRef.RowId);
            else if (child is IEnumerable items)
            {
                foreach (var item in items)
                {
                    if (item != null)
                        WalkItemRefs(item, into, depth + 1);
                }
            }
            else if (child != null && type.Namespace == "Lumina.Excel.Sheets")
                WalkItemRefs(child, into, depth + 1);
        }
    }

    private static void AddFestival(Dictionary<uint, HashSet<uint>> festivals, uint itemId, uint festival)
    {
        if (itemId == 0)
            return;
        if (!festivals.TryGetValue(itemId, out var set))
            festivals[itemId] = set = [];
        set.Add(festival);
    }

    private static ConsumableKind GetConsumableKind(Item item, ExcelSheet<ItemFood> foods)
    {
        var category = item.ItemUICategory.RowId;
        if (category != UiCategories.Meal && category != UiCategories.Medicine)
            return ConsumableKind.None;

        var isMeal = category == UiCategories.Meal;
        var stats = new HashSet<uint>();
        if (item.ItemAction.ValueNullable is { } action && action.Data.Count > 1
            && foods.TryGetRow(action.Data[1], out var food))
        {
            foreach (var param in food.Params)
            {
                if (param.BaseParam.RowId != 0)
                    stats.Add(param.BaseParam.RowId);
            }
        }

        if (stats.Overlaps([Cp, Craftsmanship, Control]))
            return isMeal ? ConsumableKind.CraftingFood : ConsumableKind.CraftingPotion;
        if (stats.Overlaps([Gp, Gathering, Perception]))
            return isMeal ? ConsumableKind.GatheringFood : ConsumableKind.GatheringPotion;
        if (isMeal)
            return ConsumableKind.CombatFood;
        if (stats.Overlaps([Strength, Dexterity, Vitality, Intelligence, Mind]))
            return ConsumableKind.StatPotion;
        return ConsumableKind.OtherMedicine;
    }
}
