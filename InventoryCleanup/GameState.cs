using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using CabinetRow = Lumina.Excel.Sheets.Cabinet;

namespace InventoryCleanup;

/// <summary>
/// Reads the glamour dresser, the armoire and the running seasonal events from game memory.
/// The dresser and armoire are only in memory after you've opened them, so what was last seen is
/// remembered per character in the settings.
/// </summary>
public sealed unsafe class GameState
{
    // HQ ids are +1,000,000 and collectable ids +500,000; the dresser can hold either.
    private const uint ItemIdModulo = 500_000;

    private readonly Plugin plugin;
    private HashSet<uint> activeFestivals = [];

    public GameState(Plugin plugin)
    {
        this.plugin = plugin;
    }

    public IReadOnlySet<uint> ActiveFestivals => activeFestivals;
    public bool DresserLoadedNow { get; private set; }
    public bool ArmoireLoadedNow { get; private set; }

    public IReadOnlySet<uint> Dresser =>
        plugin.Configuration.DresserByCharacter.TryGetValue(Plugin.PlayerState.ContentId, out var set) ? set : Empty;

    public IReadOnlySet<uint> Armoire =>
        plugin.Configuration.ArmoireByCharacter.TryGetValue(Plugin.PlayerState.ContentId, out var set) ? set : Empty;

    public bool HasSeenDresser => plugin.Configuration.DresserByCharacter.ContainsKey(Plugin.PlayerState.ContentId);
    public bool HasSeenArmoire => plugin.Configuration.ArmoireByCharacter.ContainsKey(Plugin.PlayerState.ContentId);

    private static readonly HashSet<uint> Empty = [];

    /// <summary>Call on the framework thread. Returns true when anything changed.</summary>
    public bool Update()
    {
        var contentId = Plugin.PlayerState.ContentId;
        if (contentId == 0)
            return false;

        var changed = UpdateFestivals();
        changed |= UpdateDresser(contentId);
        changed |= UpdateArmoire(contentId);
        return changed;
    }

    private bool UpdateFestivals()
    {
        var gameMain = GameMain.Instance();
        if (gameMain == null)
            return false;

        var now = new HashSet<uint>();
        foreach (var festival in gameMain->ActiveFestivals)
        {
            if (festival.Id != 0)
                now.Add(festival.Id);
        }

        if (now.SetEquals(activeFestivals))
            return false;
        activeFestivals = now;
        return true;
    }

    private bool UpdateDresser(ulong contentId)
    {
        var mirage = MirageManager.Instance();
        DresserLoadedNow = mirage != null && mirage->PrismBoxLoaded;
        if (!DresserLoadedNow)
            return false;

        var now = new HashSet<uint>();
        foreach (var id in mirage->PrismBoxItemIds)
        {
            if (id != 0)
                now.Add(id % ItemIdModulo);
        }

        return Remember(plugin.Configuration.DresserByCharacter, contentId, now);
    }

    private bool UpdateArmoire(ulong contentId)
    {
        var uiState = UIState.Instance();
        ArmoireLoadedNow = uiState != null && uiState->Cabinet.IsCabinetLoaded();
        if (!ArmoireLoadedNow)
            return false;

        var now = new HashSet<uint>();
        foreach (var row in Plugin.DataManager.GetExcelSheet<CabinetRow>())
        {
            if (row.Item.RowId != 0 && uiState->Cabinet.IsItemInCabinet(row.RowId))
                now.Add(row.Item.RowId);
        }

        return Remember(plugin.Configuration.ArmoireByCharacter, contentId, now);
    }

    private bool Remember(Dictionary<ulong, HashSet<uint>> store, ulong contentId, HashSet<uint> now)
    {
        if (store.TryGetValue(contentId, out var known) && known.SetEquals(now))
            return false;
        store[contentId] = now;
        plugin.Configuration.Save();
        return true;
    }
}
