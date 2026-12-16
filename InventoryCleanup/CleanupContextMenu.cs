using System;
using System.Collections.Generic;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Game.Text;

namespace InventoryCleanup;

/// <summary>Adds "never highlight" and "mark as junk" to the right-click menu of inventory items.</summary>
public sealed class CleanupContextMenu : IDisposable
{
    private readonly Plugin plugin;

    public CleanupContextMenu(Plugin plugin)
    {
        this.plugin = plugin;
        Plugin.ContextMenu.OnMenuOpened += OnMenuOpened;
    }

    public void Dispose()
    {
        Plugin.ContextMenu.OnMenuOpened -= OnMenuOpened;
    }

    private void OnMenuOpened(IMenuOpenedArgs args)
    {
        if (args.MenuType != ContextMenuType.Inventory || args.Target is not MenuTargetInventory target
            || target.TargetItem is not { } item || item.IsEmpty)
            return;

        var id = item.BaseItemId;
        var config = plugin.Configuration;
        var ignored = config.IgnoredItems.Contains(id);
        var junk = config.ForcedJunk.Contains(id);
        if (ignored || FindFlag(id) != null)
        {
            args.AddMenuItem(new MenuItem
            {
                Name = ignored ? "Cleanup: highlight this again" : "Cleanup: never highlight this",
                Prefix = SeIconChar.BoxedLetterC,
                PrefixColor = 45,
                OnClicked = _ => Toggle(config.IgnoredItems, id, remove: ignored),
            });
        }

        if (!ignored)
        {
            args.AddMenuItem(new MenuItem
            {
                Name = junk ? "Cleanup: unmark as junk" : "Cleanup: mark as junk",
                Prefix = SeIconChar.BoxedLetterC,
                PrefixColor = 45,
                OnClicked = _ => Toggle(config.ForcedJunk, id, remove: junk),
            });
        }
    }

    private CleanupFlag? FindFlag(uint id)
    {
        foreach (var slot in plugin.Scanner.Flagged)
        {
            if (slot.ItemId == id)
                return slot.Flag;
        }

        return null;
    }

    private void Toggle(HashSet<uint> set, uint id, bool remove)
    {
        if (remove)
            set.Remove(id);
        else
            set.Add(id);
        plugin.Configuration.Save();
        plugin.Scanner.Invalidate();
    }
}
