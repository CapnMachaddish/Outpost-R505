using System.Globalization;
using System.Text;
using Content.Shared.Access.Components;
using Content.Shared.Item;
using Content.Shared.PDA;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._WG.CustomItems;

/// <summary>What a player may write on a loadout item, and which items take it. Shared so the editor and the server agree.</summary>
public static class WGCustomItemRules
{
    /// <summary>The longest name: it has to fit on one line of the examine card.</summary>
    public const int MaxNameLength = 40;

    /// <summary>The longest description: about four lines of the examine card, for up to a dozen items on one person.</summary>
    public const int MaxDescriptionLength = 256;

    /// <summary>
    /// Player text made safe: one line of plain text without markup, brackets or invisible characters, cut to
    /// <paramref name="max"/>. Null when nothing is left. Cleaning clean text changes nothing.
    /// </summary>
    public static string? Clean(string? text, int max)
    {
        if (string.IsNullOrEmpty(text))
            return null;

        // Cut first, so a crafted message can't make the server parse megabytes of markup.
        if (text.Length > max * 4)
            text = text[..(max * 4)];

        var builder = new StringBuilder();
        var gap = false;
        foreach (var c in FormattedMessage.RemoveMarkupPermissive(text))
        {
            if (char.IsWhiteSpace(c))
            {
                gap = builder.Length > 0;
                continue;
            }

            if (!IsAllowed(c))
                continue;

            if (gap)
                builder.Append(' ');

            gap = false;
            builder.Append(c);
        }

        var clean = builder.ToString();
        if (clean.Length > max)
            clean = clean[..max].TrimEnd();

        return clean.Length == 0 ? null : clean;
    }

    /// <summary>Characters Unicode counts as letters or symbols that draw nothing: Hangul fillers, blank Braille, object placeholder.</summary>
    private const string Blanks = "\u115F\u1160\u3164\uFFA0\u2800\uFFFC";

    /// <summary>Markup characters are out, and so are the ones that draw nothing, reverse or pile up text.</summary>
    private static bool IsAllowed(char c)
    {
        if (c is '[' or ']' or '\\' || Blanks.Contains(c))
            return false;

        return char.GetUnicodeCategory(c) is not (UnicodeCategory.Control
            or UnicodeCategory.Format
            or UnicodeCategory.Surrogate
            or UnicodeCategory.PrivateUse
            or UnicodeCategory.OtherNotAssigned
            or UnicodeCategory.NonSpacingMark
            or UnicodeCategory.EnclosingMark);
    }

    /// <summary>
    /// The item of a loadout that carries the text: the first one it puts on, else holds, else packs, that may have it.
    /// Null when it gives none.
    /// </summary>
    public static EntProtoId? ItemOf(LoadoutPrototype loadout, IPrototypeManager prototypes, IComponentFactory factory)
    {
        foreach (var item in loadout.Equipment.Values)
        {
            if (CanCustomize(item, prototypes, factory))
                return item;
        }

        foreach (var item in loadout.Inhand)
        {
            if (CanCustomize(item, prototypes, factory))
                return item;
        }

        foreach (var items in loadout.Storage.Values)
        {
            foreach (var item in items)
            {
                if (CanCustomize(item, prototypes, factory))
                    return item;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether an item may carry player text. Stacks merge and split, so the text would jump between them. ID cards and
    /// PDAs say who someone is, which is not the player's to write.
    /// </summary>
    public static bool CanCustomize(EntProtoId item, IPrototypeManager prototypes, IComponentFactory factory)
    {
        return prototypes.TryIndex(item, out var proto)
               && proto.HasComp<ItemComponent>(factory)
               && !proto.HasComp<StackComponent>(factory)
               && !proto.HasComp<IdCardComponent>(factory)
               && !proto.HasComp<PdaComponent>(factory);
    }
}
