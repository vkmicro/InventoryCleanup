using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using InventoryCleanup.Windows;

namespace InventoryCleanup;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IGameInventory GameInventory { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static IUnlockState UnlockState { get; private set; } = null!;
    [PluginService] internal static IContextMenu ContextMenu { get; private set; } = null!;
    [PluginService] internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private static readonly string[] CommandNames = ["/invclean", "/cleanup"];
    private static readonly TimeSpan StateInterval = TimeSpan.FromSeconds(1);

    public Configuration Configuration { get; }
    public GameState GameState { get; }
    public InventoryScanner Scanner { get; }
    private InventoryOverlay Overlay { get; }
    private CleanupContextMenu CleanupContextMenu { get; }
    private TooltipDecorator TooltipDecorator { get; }

    /// <summary>Facts for every item, built in the background on load. Null until ready.</summary>
    public IReadOnlyDictionary<uint, ItemFacts>? Facts { get; private set; }
    public IReadOnlyDictionary<ConsumableKind, int> NewestItemLevels { get; private set; } = new Dictionary<ConsumableKind, int>();
    public string? LoadError { get; private set; }

    public readonly WindowSystem WindowSystem = new("InventoryCleanup");
    private MainWindow MainWindow { get; }
    private ConfigWindow ConfigWindow { get; }

    private DateTime nextStateCheck = DateTime.MinValue;

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Configuration.Migrate();

        GameState = new GameState(this);
        Scanner = new InventoryScanner(this);
        Overlay = new InventoryOverlay(this);
        CleanupContextMenu = new CleanupContextMenu(this);
        TooltipDecorator = new TooltipDecorator(this);
        MainWindow = new MainWindow(this);
        ConfigWindow = new ConfigWindow(this);

        WindowSystem.AddWindow(MainWindow);
        WindowSystem.AddWindow(ConfigWindow);

        foreach (var command in CommandNames)
        {
            CommandManager.AddHandler(command, new CommandInfo(OnCommand)
            {
                HelpMessage = "Open the inventory cleanup list. Add \"refresh\" to rescan your bags, \"config\" for settings, \"toggle\" to turn highlights on/off.",
                ShowInHelp = command == CommandNames[0],
            });
        }

        PluginInterface.UiBuilder.Draw += Draw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleConfigUi;
        Framework.Update += OnFrameworkUpdate;

        LoadFacts();
    }

    public void Dispose()
    {
        Framework.Update -= OnFrameworkUpdate;
        PluginInterface.UiBuilder.Draw -= Draw;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfigUi;

        WindowSystem.RemoveAllWindows();
        foreach (var command in CommandNames)
            CommandManager.RemoveHandler(command);

        TooltipDecorator.Dispose();
        CleanupContextMenu.Dispose();
        Scanner.Dispose();
    }

    private void LoadFacts()
    {
        Task.Run(() =>
        {
            try
            {
                var facts = ItemFactsBuilder.Build(DataManager.Excel);
                var newest = Categorizer.NewestItemLevels(facts.Values);
                Framework.RunOnFrameworkThread(() =>
                {
                    Facts = facts;
                    NewestItemLevels = newest;
                    Scanner.Invalidate();
                    Log.Information($"Loaded facts for {facts.Count} items");
                });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to read item data");
                LoadError = ex.Message;
            }
        });
    }

    private void Draw()
    {
        Overlay.Draw();
        WindowSystem.Draw();
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        if (DateTime.Now >= nextStateCheck)
        {
            nextStateCheck = DateTime.Now + StateInterval;
            if (GameState.Update())
                Scanner.Invalidate();
        }

        Scanner.Update();
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "config":
            case "settings":
                ToggleConfigUi();
                break;
            case "refresh":
                RefreshInventory();
                break;
            case "toggle":
                Configuration.ShowHighlights = !Configuration.ShowHighlights;
                Configuration.Save();
                break;
            default:
                ToggleMainUi();
                break;
        }
    }

    /// <summary>Re-reads the dresser/armoire/events and rescans the bags right away, on the game thread.</summary>
    public void RefreshInventory()
    {
        Framework.RunOnFrameworkThread(() =>
        {
            GameState.Update();
            Scanner.RefreshNow();
        });
    }

    /// <summary>Call after changing settings that affect which items get flagged.</summary>
    public void SettingsChanged()
    {
        Configuration.Save();
        Scanner.Invalidate();
    }

    public void ToggleMainUi() => MainWindow.Toggle();
    public void ToggleConfigUi() => ConfigWindow.Toggle();
}
