# Inventory Cleanup

A Dalamud dev plugin (not on the official plugin repo) that makes items you can get rid of glitter in your inventory. It only reads
and highlights. It never moves, sells or discards anything, so it stays inside Dalamud's rules.

| # | Category | Default look | What counts |
| --- | --- | --- | --- |
| 1 | Junk | white glitter | Sells for gil and isn't used anywhere: no recipe, shop, turn-in, desynth, reduction, bait, map, Skybuilders', Island Sanctuary or similar use. |
| 2 | Old seasonal event items | green glitter | "Seasonal Miscellany" items whose event isn't running. Items tied to an event shop follow that event. Items that can't be tied to an event are held back while any event runs (toggle). |
| 3 | Outdated food and potions | yellow glint | 50+ item levels (adjustable) below the newest item of the same kind. Combat food, crafting food, gathering food, stat potions, tisanes and other medicine are each compared only with their own kind. |
| 4 | Already in glamour | purple glitter | Gear whose copy is already in your glamour dresser or armoire. |
| 5 | Use it or sell it | pink glitter | Unlock items (minions, mounts, emotes, cards, orchestrion rolls, hairstyles...). "Already learned: sell" or "Not learned yet: use it". |
| 6 | Trade it in | blue glitter | Untradable items an exchange shop takes as payment (raid tokens, Holorings, totems, books...), plus old exchange tokens. |
| 7 | Furniture | brown glitter | Furnishings, housing exterior and interior parts, paintings. |
| 8 | Outdated materia | cyan glitter | Grade XI and lower (adjustable). |
| 9 | Crafting materials | red border | Materials some recipe uses. |

If an item fits more than one category, it gets the first one in this order:
Glamour, Use/Sell, Seasonal, Trade in, Outdated food, Materia, Furniture, Crafting, Junk.

Hovering a highlighted item colors its name in the game's tooltip with the highlight color and adds a
"Cleanup: ..." line saying why (toggle in Settings). If the game's tooltip layout ever changes, the plugin
leaves tooltips alone and writes the layout it found to `/xllog`.

Each category can be turned off, recolored (with transparency), and given one of these effects:
**Glitter**, **Glint / sparkle**, **Pulse**, **Pulse once** (when the inventory opens), or **Just highlight border**.
Border thickness, animation speed and sparkle count apply to all categories.

## Build

```
cd InventoryCleanup
dotnet build -c Release
dotnet test -c Release
```

The plugin is built to `InventoryCleanup\bin\x64\Release\InventoryCleanup.dll`.

## Load in game

1. `/xlsettings` → Experimental → Dev Plugin Locations → add
   the full path to `InventoryCleanup\bin\x64\Release\InventoryCleanup.dll` in your clone → Save.
2. `/xlplugins` → Dev Tools → Installed Dev Plugins → enable **Inventory Cleanup**.
3. **Open your glamour dresser and your armoire once** (at an inn or housing). The game only loads them
   while they're open. The plugin remembers them per character after that, and updates whenever you open them again.

## Commands

- `/invclean` (or `/cleanup`) opens the list of everything flagged, with where it is and why.
- `/invclean refresh` rescans your bags right now (the **Refresh inventory** button in the list does the same).
- `/invclean config` opens settings.
- `/invclean toggle` turns highlights on and off.

## Fixing wrong calls

Right-click an item in your inventory:
- **Cleanup: never highlight this** stops highlighting it.
- **Cleanup: mark as junk** always flags it as junk.

You can also right-click rows in the `/invclean` list. Both lists can be edited under Settings → My overrides.

## How it works

| File | Job |
| --- | --- |
| `ItemFactsBuilder.cs` | Reads the game data sheets once on load (Lumina) and records facts per item (used in a recipe/shop/turn-in, festival shops, food kind...). |
| `Categorizer.cs` | The five rules. Pure logic, unit-tested. |
| `GameState.cs` | Reads the glamour dresser (`MirageManager`), armoire (`UIState.Cabinet`) and running events (`GameMain.ActiveFestivals`). |
| `InventoryScanner.cs` | Rescans bags 1-4 whenever the inventory changes, and at least every 5 s. |
| `InventoryOverlay.cs` | Finds the inventory slot grids (normal, large and expanded layouts) and draws the effects with ImGui. |
| `DisplayOrder.cs` | FFXIV sorts the inventory on the client (ITEMODR.DAT, `ItemOrderModule.InventorySorter`), so the window doesn't show items in their real bag/slot order. This maps real positions to where they're shown. |
| `ScreenRegions.cs` | Cuts the screen around tooltips and menus so highlights look like they sit behind them. |
| `PageMatcher.cs` | Checks which bag a grid is showing by comparing slot icons, and only lets a highlight through when the slot on screen still shows the flagged item's icon. |
| `GlowEffects.cs` | The animations as pure math (unit-tested). |
| `CleanupContextMenu.cs` | The right-click menu items. |
| `TooltipDecorator.cs` / `TooltipText.cs` | Colors the name and adds the reason in the game's item tooltip (the name text node's color, and field 13 of string array `ItemDetail`). |

Tests (`InventoryCleanup.Tests`, 122 tests) cover the rules, effects and page matching, and also run the rules
against the real game files on this PC. If the game isn't in the Steam default folder, set `FFXIV_SQPACK`
to its `game\sqpack` folder.

## Known limits

- Only bags 1-4. The armoury chest, saddlebags and retainers aren't scanned.
- Gear that's only stored inside a dresser **outfit set** isn't counted as "in glamour" yet.
- Highlights are drawn by Dalamud above the game's UI. They're cut out where the item tooltip, right-click
  menus and similar popups cover the inventory, but an ordinary game window dragged over the inventory
  will still show highlights through it.
- "Junk" is a best guess from game data. Use the right-click overrides for anything it gets wrong.

## License

MIT. See [LICENSE](LICENSE).
