using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._WG.CustomItems;

/// <summary>What a player wrote on an item that comes inside their loadout pick. Every copy of the item in there carries it.</summary>
[Serializable, NetSerializable, DataDefinition]
public sealed partial class WGNestedItemText
{
    /// <summary>The item inside, by its prototype.</summary>
    [DataField]
    public EntProtoId Item;

    [DataField]
    public string? Name;

    [DataField]
    public string? Description;
}

/// <summary>What a player wrote on one item, with what the item really is, as shown to whoever examines it.</summary>
[Serializable, NetSerializable]
public sealed class WGCustomItemLine(string item, string? name, string? description)
{
    /// <summary>The item's own name, always shown beside the custom one.</summary>
    public string Item = item;

    public string? Name = name;

    public string? Description = description;

    /// <summary>Markup for the item's own examine text. Each part is labelled, so it can't pass for the game's text.</summary>
    public List<string> ExamineLines()
    {
        var lines = new List<string>();
        if (Name != null)
        {
            lines.Add(Loc.GetString("wg-custom-item-examine-name",
                ("name", FormattedMessage.EscapeText(Name)),
                ("item", FormattedMessage.EscapeText(Item))));
        }

        AddDescription(lines);
        return lines;
    }

    /// <summary>Markup for the list of custom items on whoever wears it, labelled like the item's own.</summary>
    public List<string> WornLines()
    {
        var item = FormattedMessage.EscapeText(Item);
        var lines = new List<string>
        {
            Name == null
                ? Loc.GetString("wg-custom-item-worn-unnamed", ("item", item))
                : Loc.GetString("wg-custom-item-worn-name", ("name", FormattedMessage.EscapeText(Name)), ("item", item)),
        };

        AddDescription(lines);
        return lines;
    }

    private void AddDescription(List<string> lines)
    {
        if (Description != null)
            lines.Add(Loc.GetString("wg-custom-item-examine-description", ("description", FormattedMessage.EscapeText(Description))));
    }
}
