using System.Globalization;
using System.Text;
using Content.Shared.Access.Components;
using Content.Shared.Containers;
using Content.Shared.Item;
using Content.Shared.PDA;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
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

    /// <summary>The most kinds of item inside one pick that take text, so a filled backpack doesn't flood the window.</summary>
    public const int MaxNested = 8;

    /// <summary>How deep items inside items are looked for: a box in a case in a bag.</summary>
    public const int MaxDepth = 3;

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
    /// The items a loadout's items come filled with that take text of their own, nearest first, at most
    /// <see cref="MaxNested"/>. The one that carries the pick's own text is left out.
    /// </summary>
    public static List<EntProtoId> NestedOf(LoadoutPrototype loadout, IPrototypeManager prototypes, IComponentFactory factory)
    {
        var found = new List<EntProtoId>();
        var top = ItemOf(loadout, prototypes, factory);
        var opened = new HashSet<EntProtoId>();

        var holders = new List<EntProtoId>(loadout.Equipment.Values);
        holders.AddRange(loadout.Inhand);
        foreach (var items in loadout.Storage.Values)
        {
            holders.AddRange(items);
        }

        for (var depth = 0; depth < MaxDepth && holders.Count > 0; depth++)
        {
            var inside = new List<EntProtoId>();
            foreach (var holder in holders)
            {
                if (!opened.Add(holder) || !prototypes.TryIndex(holder, out var proto))
                    continue;

                foreach (var item in ContentsOf(proto, factory))
                {
                    inside.Add(item);
                    if (item == top || found.Contains(item) || !CanCustomize(item, prototypes, factory))
                        continue;

                    found.Add(item);
                    if (found.Count == MaxNested)
                        return found;
                }
            }

            holders = inside;
        }

        return found;
    }

    /// <summary>What an item may come filled with, whether or not a roll decides it.</summary>
    private static List<EntProtoId> ContentsOf(EntityPrototype proto, IComponentFactory factory)
    {
        var contents = new List<EntProtoId>();
        if (proto.TryComp<StorageFillComponent>(out var storage, factory))
        {
            foreach (var entry in storage.Contents)
            {
                if (entry.PrototypeId is { } item)
                    contents.Add(item);
            }
        }

        if (proto.TryComp<ContainerFillComponent>(out var containers, factory))
        {
            foreach (var items in containers.Containers.Values)
            {
                foreach (var item in items)
                {
                    contents.Add(item);
                }
            }
        }

        return contents;
    }

    /// <summary>
    /// Text on nested items made safe: only for items in <paramref name="allowed"/>, cleaned, one entry an item. Null when
    /// nothing is left.
    /// </summary>
    public static List<WGNestedItemText>? CleanNested(List<WGNestedItemText> texts, List<EntProtoId> allowed)
    {
        var clean = new List<WGNestedItemText>();
        for (var i = 0; i < texts.Count && i < MaxNested; i++)
        {
            // A crafted message may hold an empty entry.
            if (texts[i] is not { } text || !allowed.Contains(text.Item) || clean.Exists(t => t.Item == text.Item))
                continue;

            var name = Clean(text.Name, MaxNameLength);
            var description = Clean(text.Description, MaxDescriptionLength);
            if (name != null || description != null)
                clean.Add(new WGNestedItemText { Item = text.Item, Name = name, Description = description });
        }

        return clean.Count == 0 ? null : clean;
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
