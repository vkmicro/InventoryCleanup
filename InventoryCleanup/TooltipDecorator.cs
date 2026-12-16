using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using FFXIVClientStructs.FFXIV.Client.Graphics;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;

namespace InventoryCleanup;

/// <summary>
/// When you hover a highlighted item, colors its name in the game's tooltip with the highlight color
/// and adds a "Cleanup:" line saying why. The name field is only read to make sure the tooltip is for this item.
/// </summary>
public sealed unsafe class TooltipDecorator : IDisposable
{
    // Fields of the ItemDetail string array (StringArrayType.ItemDetail).
    private const int NameField = 0;
    private const int DescriptionField = 13;
    private const uint ItemIdModulo = 500_000;

    private readonly Plugin plugin;
    private byte[]? lastDescription;

    // The name color the game had before we recolored it, and the color we set, so it can be put back.
    private ByteColor? originalNameColor;
    private ByteColor? appliedNameColor;
    private bool loggedLayout;

    public TooltipDecorator(Plugin plugin)
    {
        this.plugin = plugin;
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreRequestedUpdate, "ItemDetail", OnItemDetailUpdate);
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreDraw, "ItemDetail", OnItemDetailDraw);
    }

    public void Dispose()
    {
        Plugin.AddonLifecycle.UnregisterListener(AddonEvent.PreRequestedUpdate, "ItemDetail", OnItemDetailUpdate);
        Plugin.AddonLifecycle.UnregisterListener(AddonEvent.PreDraw, "ItemDetail", OnItemDetailDraw);
    }

    private FlaggedSlot? HoveredFlag()
    {
        var itemId = (uint)(Plugin.GameGui.HoveredItem % ItemIdModulo);
        return itemId == 0 ? null : plugin.Scanner.Flagged.FirstOrDefault(f => f.ItemId == itemId);
    }

    /// <summary>
    /// The game colors the name by rarity on the text node itself and ignores color codes in the name,
    /// so the node's color is set right before each draw, and put back for items that aren't flagged.
    /// </summary>
    private void OnItemDetailDraw(AddonEvent type, AddonArgs args)
    {
        var addon = (AddonItemDetail*)args.Addon.Address;
        if (addon == null || addon->ItemNameText == null)
            return;

        var node = addon->ItemNameText;
        var flagged = plugin.Configuration.ShowHoverReason ? HoveredFlag() : null;
        if (flagged == null)
        {
            if (appliedNameColor is { } applied && Same(node->TextColor, applied) && originalNameColor is { } original)
                node->TextColor = original;
            appliedNameColor = null;
            return;
        }

        var color = plugin.Configuration.Style(flagged.Flag.Category).Color;
        var wanted = new ByteColor
        {
            R = (byte)(Math.Clamp(color.X, 0, 1) * 255),
            G = (byte)(Math.Clamp(color.Y, 0, 1) * 255),
            B = (byte)(Math.Clamp(color.Z, 0, 1) * 255),
            A = 255,
        };

        if (appliedNameColor is not { } current || !Same(node->TextColor, current))
            originalNameColor = node->TextColor;
        node->TextColor = wanted;
        appliedNameColor = wanted;
    }

    private static bool Same(ByteColor a, ByteColor b) => a.R == b.R && a.G == b.G && a.B == b.B && a.A == b.A;

    private void OnItemDetailUpdate(AddonEvent type, AddonArgs args)
    {
        if (!plugin.Configuration.ShowHoverReason || args is not AddonRequestedUpdateArgs update || update.StringArrayData == 0)
            return;

        var flagged = HoveredFlag();
        if (flagged == null)
            return;
        var itemId = flagged.ItemId;

        var strings = ((StringArrayData**)update.StringArrayData)[(int)StringArrayType.ItemDetail];
        if (strings == null || strings->Size <= DescriptionField)
            return;

        var name = Read(strings, NameField);
        if (!TooltipText.Looks(name, flagged.Name))
        {
            LogLayoutOnce(strings, flagged.Name);
            return;
        }

        var style = plugin.Configuration.Style(flagged.Flag.Category);

        var description = Read(strings, DescriptionField);
        if (!DescriptionMatches(description, itemId))
        {
            LogLayoutOnce(strings, flagged.Name);
            return;
        }

        if (lastDescription != null && description.Data.Span.SequenceEqual(lastDescription))
            return;
        var withReason = TooltipText.AddReason(description, Configuration.ShortLabel(flagged.Flag.Category), flagged.Flag.Reason, style.Color);
        if (withReason == null)
            return;
        lastDescription = withReason;
        Write(strings, DescriptionField, withReason);
    }

    private static bool DescriptionMatches(ReadOnlySeString field, uint itemId)
    {
        if (field.ExtractText().Contains(TooltipText.Marker, StringComparison.Ordinal))
            return true;
        if (!Plugin.DataManager.GetExcelSheet<Item>().TryGetRow(itemId, out var item))
            return false;
        var expected = item.Description.ExtractText();
        return expected.Length == 0 ? field.Data.IsEmpty : TooltipText.Looks(field, expected);
    }

    private static ReadOnlySeString Read(StringArrayData* strings, int index)
    {
        var pointer = (byte*)strings->StringArray[index].Value;
        if (pointer == null)
            return new ReadOnlySeString(Array.Empty<byte>());
        return new ReadOnlySeString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(pointer).ToArray());
    }

    private static void Write(StringArrayData* strings, int index, byte[] value)
    {
        strings->SetValue(index, value, false, true, true);
    }

    /// <summary>If the game's tooltip layout isn't what's expected, write it to /xllog once so it can be fixed.</summary>
    private void LogLayoutOnce(StringArrayData* strings, string itemName)
    {
        if (loggedLayout)
            return;
        loggedLayout = true;

        var dump = new StringBuilder($"Tooltip layout didn't match for \"{itemName}\"; leaving tooltips alone. Fields:");
        for (var i = 0; i < Math.Min(strings->Size, 40); i++)
        {
            var text = Read(strings, i).ExtractText().Replace("\n", " ");
            if (text.Length > 0)
                dump.Append($"\n  [{i}] {(text.Length > 60 ? text[..60] : text)}");
        }

        Plugin.Log.Warning(dump.ToString());
    }
}
