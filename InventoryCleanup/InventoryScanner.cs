using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Inventory;
using Dalamud.Game.Inventory.InventoryEventArgTypes;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;

namespace InventoryCleanup;

/// <summary>Scans bags 1-4 and keeps the list of slots to highlight up to date.</summary>
public sealed unsafe class InventoryScanner : IDisposable
{
    public static readonly GameInventoryType[] Pages =
    [
        GameInventoryType.Inventory1, GameInventoryType.Inventory2,
        GameInventoryType.Inventory3, GameInventoryType.Inventory4,
    ];

    private static readonly TimeSpan FallbackInterval = TimeSpan.FromSeconds(5);

    // Sorting the inventory only changes the client-side order, which fires no inventory event.
    private static readonly TimeSpan LayoutInterval = TimeSpan.FromSeconds(1);

    private readonly Plugin plugin;
    private bool dirty = true;
    private DateTime nextScan = DateTime.MinValue;
    private DateTime nextLayout = DateTime.MinValue;
    private IReadOnlyList<IReadOnlyList<uint>> containerIcons = [];
    private IReadOnlyDictionary<(int Page, int Slot), FlaggedSlot> containerFlags = new Dictionary<(int, int), FlaggedSlot>();

    public InventoryScanner(Plugin plugin)
    {
        this.plugin = plugin;
        Plugin.GameInventory.InventoryChanged += OnInventoryChanged;
    }

    public void Dispose()
    {
        Plugin.GameInventory.InventoryChanged -= OnInventoryChanged;
    }

    public IReadOnlyList<FlaggedSlot> Flagged { get; private set; } = [];

    /// <summary>
    /// Candidate on-screen layouts (the game's sort order read two ways, plus unsorted). The overlay picks
    /// whichever matches the icons actually on screen.
    /// </summary>
    public IReadOnlyList<DisplayLayout> Layouts { get; private set; } = [];

    /// <summary>The layout that last matched the screen; set by the overlay.</summary>
    public int PreferredLayout { get; set; }

    public DisplayLayout? CurrentLayout => PreferredLayout < Layouts.Count ? Layouts[PreferredLayout] : null;

    public void Invalidate() => dirty = true;

    public DateTime LastScan { get; private set; }

    /// <summary>Throws away the current results and rescans right now.</summary>
    public void RefreshNow()
    {
        Flagged = [];
        Layouts = [];
        dirty = true;
        Update();
    }

    private void OnInventoryChanged(IReadOnlyCollection<InventoryEventArgs> events) => dirty = true;

    /// <summary>Call on the framework thread.</summary>
    public void Update()
    {
        if (plugin.Facts == null || Plugin.PlayerState.ContentId == 0)
            return;
        if (dirty || DateTime.Now >= nextScan)
        {
            dirty = false;
            nextScan = DateTime.Now + FallbackInterval;
            Scan(plugin.Facts);
            nextLayout = DateTime.MinValue;
        }

        if (DateTime.Now >= nextLayout)
        {
            nextLayout = DateTime.Now + LayoutInterval;
            BuildLayouts();
        }
    }

    private void BuildLayouts()
    {
        var layouts = new List<DisplayLayout>();
        var module = ItemOrderModule.Instance();
        var sorter = module != null ? module->InventorySorter : null;
        if (sorter != null)
        {
            var byPosition = new List<(int Page, int Slot)?>();
            var byIndex = new List<(int Page, int Slot)?>();
            var count = (int)sorter->Items.LongCount;
            for (var i = 0; i < count; i++)
            {
                var entry = sorter->Items[i].Value;
                (int, int)? real = entry != null ? (entry->Page, entry->Slot) : null;
                byPosition.Add(real);

                if (entry == null)
                    continue;
                while (byIndex.Count <= entry->Index)
                    byIndex.Add(null);
                byIndex[entry->Index] = real;
            }

            layouts.Add(DisplayOrder.Build("sorted", byPosition, containerIcons, containerFlags));
            layouts.Add(DisplayOrder.Build("sorted by index", byIndex, containerIcons, containerFlags));
        }

        layouts.Add(DisplayOrder.Build("unsorted", DisplayOrder.Identity(Pages.Length), containerIcons, containerFlags));
        Layouts = layouts;
    }

    private void Scan(IReadOnlyDictionary<uint, ItemFacts> facts)
    {
        var context = BuildContext();
        var flagged = new List<FlaggedSlot>();
        var pageIcons = new List<IReadOnlyList<uint>>();

        for (var page = 0; page < Pages.Length; page++)
        {
            var icons = new uint[PageMatcher.SlotsPerPage];
            foreach (var item in Plugin.GameInventory.GetInventoryItems(Pages[page]))
            {
                if (item.IsEmpty || item.InventorySlot >= icons.Length || !facts.TryGetValue(item.BaseItemId, out var fact))
                    continue;

                icons[item.InventorySlot] = fact.Icon;
                if (Categorizer.Categorize(fact, context) is { } flag)
                {
                    flagged.Add(new FlaggedSlot(page, (int)item.InventorySlot, fact.Id, fact.Icon, fact.Name, item.Quantity, item.IsHq, flag));
                }
            }

            pageIcons.Add(icons);
        }

        Flagged = flagged;
        containerFlags = flagged.ToDictionary(f => (f.Page, f.Slot));
        containerIcons = pageIcons;
        LastScan = DateTime.Now;
    }

    private CategorizerContext BuildContext()
    {
        var config = plugin.Configuration;
        var items = Plugin.DataManager.GetExcelSheet<Item>();
        var unlockCache = new Dictionary<uint, UnlockStatus>();

        return new CategorizerContext
        {
            DresserItems = plugin.GameState.Dresser,
            ArmoireItems = plugin.GameState.Armoire,
            ActiveFestivals = plugin.GameState.ActiveFestivals,
            NewestItemLevels = plugin.NewestItemLevels,
            Ignored = config.IgnoredItems,
            ForcedJunk = config.ForcedJunk,
            Unlock = id =>
            {
                if (unlockCache.TryGetValue(id, out var cached))
                    return cached;
                var status = UnlockStatus.NotUnlockable;
                if (items.TryGetRow(id, out var row) && Plugin.UnlockState.IsItemUnlockable(row))
                    status = Plugin.UnlockState.IsItemUnlocked(row) ? UnlockStatus.Unlocked : UnlockStatus.NotUnlocked;
                return unlockCache[id] = status;
            },
            Options = new CategorizerOptions
            {
                Enabled = config.Styles.Where(s => s.Enabled).Select(s => s.Category).ToHashSet(),
                ConsumableItemLevelGap = config.ConsumableItemLevelGap,
                IncludeUnlearnedUnlocks = config.IncludeUnlearnedUnlocks,
                HoldUnknownSeasonalDuringEvents = config.HoldUnknownSeasonalDuringEvents,
                OutdatedMateriaMaxGrade = config.OutdatedMateriaMaxGrade,
            },
        };
    }
}
