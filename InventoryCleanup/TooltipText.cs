using System;
using System.Numerics;
using Lumina.Text;
using Lumina.Text.ReadOnly;

namespace InventoryCleanup;

/// <summary>
/// Builds the edited item tooltip text: a "Cleanup:" line under the description. Uses only Lumina's text types so it can be tested outside the game.
/// </summary>
public static class TooltipText
{
    public const string Marker = "Cleanup: ";

    /// <summary>The description with the reason added on a new paragraph, or null if it's already there.</summary>
    public static byte[]? AddReason(ReadOnlySeString description, string category, string reason, Vector4 color)
    {
        if (description.ExtractText().Contains(Marker, StringComparison.Ordinal))
            return null;

        var builder = new SeStringBuilder().Append(description);
        if (!description.Data.IsEmpty)
            builder.AppendNewLine().AppendNewLine();
        return builder
            .PushColorRgba(color with { W = 1 })
            .Append($"{Marker}{category}")
            .PopColor()
            .Append($" - {reason}")
            .ToArray();
    }

    /// <summary>
    /// Whether a tooltip field is the one for this item: its text must start with the expected text
    /// (names can carry an HQ icon or other glyphs after them, descriptions run on).
    /// </summary>
    public static bool Looks(ReadOnlySeString field, string expectedStart)
    {
        if (expectedStart.Length == 0)
            return false;
        var text = field.ExtractText();
        var length = Math.Min(expectedStart.Length, 24);
        return text.Length >= length && string.CompareOrdinal(text, 0, expectedStart, 0, length) == 0;
    }
}
