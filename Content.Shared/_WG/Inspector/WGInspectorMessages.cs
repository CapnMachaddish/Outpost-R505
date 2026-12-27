using Content.Shared.Administration;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Inspector;

/// <summary>
/// Where a value is: a component by its registered name, then one step per level below it. A step is a field's name, or
/// into a list <c>#3</c> (its place), into a dictionary <c>@text</c> (its key) and into a set <c>=text</c> (the entry).
/// </summary>
[Serializable, NetSerializable]
public sealed class WGInspectorPath
{
    public string Component = string.Empty;
    public string[] Steps = Array.Empty<string>();

    public WGInspectorPath()
    {
    }

    public WGInspectorPath(string component, params string[] steps)
    {
        Component = component;
        Steps = steps;
    }

    /// <summary>One text per path, to compare and look up by.</summary>
    public string Key => $"{Component}\n{string.Join("\n", Steps)}";

    /// <summary>The path one level further down.</summary>
    public WGInspectorPath Below(string step)
    {
        var steps = new string[Steps.Length + 1];
        Steps.CopyTo(steps, 0);
        steps[Steps.Length] = step;
        return new WGInspectorPath { Component = Component, Steps = steps };
    }

    /// <summary>The path as staff read it, in the window and in the log.</summary>
    public override string ToString()
    {
        return $"{Component}.{string.Join(".", Steps)}";
    }
}

/// <summary>A value as text.</summary>
[Serializable, NetSerializable]
public struct WGInspectorValue
{
    public string? Text;

    /// <summary>There is no value.</summary>
    public bool Null;

    /// <summary>The text was too long and ends early.</summary>
    public bool Cut;

    /// <summary>How many entries a list has; null for anything else.</summary>
    public int? Count;

    /// <summary>Whether two values read the same.</summary>
    public static bool Same(WGInspectorValue a, WGInspectorValue b)
    {
        return a.Null == b.Null && a.Cut == b.Cut && a.Count == b.Count && (a.Text ?? string.Empty) == (b.Text ?? string.Empty);
    }
}

/// <summary>What control fits a value.</summary>
[Serializable, NetSerializable]
public enum WGInspectorKind : byte
{
    Text,
    Bool,
    Number,
    Color,
    Enum,
    Prototype,
    Entity,
    List,
    Object,
}

/// <summary>Where a component of an entity comes from.</summary>
[Serializable, NetSerializable]
public enum WGInspectorOrigin : byte
{
    /// <summary>The entity's prototype has it.</summary>
    Prototype,

    /// <summary>It was added in the round.</summary>
    Added,

    /// <summary>The prototype has it, the entity no longer does.</summary>
    Missing,
}

/// <summary>What a change does to the value at a path.</summary>
[Serializable, NetSerializable]
public enum WGInspectorOp : byte
{
    /// <summary>Writes a new value.</summary>
    Set,

    /// <summary>Adds an entry to the list at the path.</summary>
    Add,

    /// <summary>Takes the entry at the path out of its list.</summary>
    Remove,
}

/// <summary>Which entities a change to many is offered for, seen from the one in the window.</summary>
[Serializable, NetSerializable]
public enum WGInspectorScope : byte
{
    /// <summary>The same prototype on the same ship.</summary>
    ShipPrototype,

    /// <summary>Anything on the same ship that has the component.</summary>
    ShipComponent,

    /// <summary>The same prototype on the same map.</summary>
    MapPrototype,
}

/// <summary>One line of the window: a field, or an entry of a list that is open.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorRow
{
    public WGInspectorPath Path = new();
    public string Name = string.Empty;

    /// <summary>The name of the value's type, for the tooltip and for editors registered by type.</summary>
    public string Type = string.Empty;

    public int Depth;
    public WGInspectorKind Kind;
    public WGInspectorValue Value;
    public bool Editable;
    public bool Nullable;

    /// <summary>Every component has it, for the engine to keep track of it.</summary>
    public bool Engine;

    /// <summary>Whether there are rows below this one to ask for, and whether they were.</summary>
    public bool CanOpen;
    public bool Opened;

    /// <summary>A list that takes new entries; one with keys takes a key too.</summary>
    public bool CanAdd;
    public bool HasKeys;

    /// <summary>An entry that can be taken out of its list.</summary>
    public bool CanRemove;

    /// <summary>The value isn't what the prototype gives it, and what that is.</summary>
    public bool Differs;
    public WGInspectorValue Original;

    /// <summary>The names an enum has.</summary>
    public string[]? Options;

    /// <summary>The kind of prototype the value names.</summary>
    public string? ProtoKind;

    /// <summary>The entity the value is.</summary>
    public NetEntity? Link;
    public string? LinkName;
}

/// <summary>A component in the list on the left.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorComponentRow
{
    public string Name = string.Empty;
    public int Fields;
    public WGInspectorOrigin Origin;
    public bool CanRemove;

    /// <summary>Whether the search and the filter find something in it. True for all when neither is in use.</summary>
    public bool Hit = true;

    /// <summary>How well the search fits it, 0 the best. The list isn't sorted by it, but the best one is opened.</summary>
    public int Rank;
}

/// <summary>What a card's button asks for before it is pressed.</summary>
[Serializable, NetSerializable]
public enum WGInspectorInput : byte
{
    None,
    Number,
    Prototype,
    PrototypeAndNumber,
}

/// <summary>A button on a card.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorCardButton
{
    /// <summary>What the card is told to do, and to which of its parts.</summary>
    public string Action = string.Empty;
    public string Target = string.Empty;

    public string Label = string.Empty;

    /// <summary>A Font Awesome name.</summary>
    public string? Icon;

    public WGInspectorInput Input;
    public string? ProtoKind;

    /// <summary>The number the field starts with.</summary>
    public string Number = string.Empty;

    /// <summary>Set when it can't be undone: the sentence shown before the second press.</summary>
    public string? Warning;

    /// <summary>Set while there is nothing for it to do: why, as a sentence.</summary>
    public string? Off;

    /// <summary>A flag it needs besides the one for changing things.</summary>
    public AdminFlags Needs;
}

/// <summary>A line on a card.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorCardLine
{
    public string Text = string.Empty;
    public int Depth;
    public NetEntity? Link;
    public List<WGInspectorCardButton> Buttons = new();
}

/// <summary>A component shown readably, with actions that go through its own system.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorCardState
{
    /// <summary>The component's registered name; there is one card for each.</summary>
    public string Component = string.Empty;
    public string Title = string.Empty;
    public List<WGInspectorCardLine> Lines = new();
}

/// <summary>A change made from the Inspector.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorHistoryRow
{
    public int Id;
    public string Text = string.Empty;
    public string Old = string.Empty;
    public string New = string.Empty;
    public bool CanUndo;
}

/// <summary>An entity a change to many would reach.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorManyRow
{
    public NetEntity Entity;
    public string Name = string.Empty;
    public WGInspectorValue Value;
}

/// <summary>Asks to see an entity. Sent again for each refresh, as the server keeps nothing between requests.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorViewRequest : EntityEventArgs
{
    /// <summary>Returned with the answer, so that an old one can be dropped.</summary>
    public int Sequence;
    public NetEntity Entity;
    public string? Component;
    public List<WGInspectorPath> Open = new();
    public List<WGInspectorPath> Pins = new();
    public string Search = string.Empty;
    public bool OnlyDifferent;
}

/// <summary>What the window shows.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorView : EntityEventArgs
{
    public int Sequence;
    public NetEntity Entity;

    /// <summary>The entity no longer exists.</summary>
    public bool Gone;

    public string Name = string.Empty;
    public string? Prototype;
    public bool CanChange;

    /// <summary>The user name of the player whose mind is in it, for viewers who may open the Player Panel.</summary>
    public string? Player;

    public List<WGInspectorComponentRow> Components = new();
    public string? Component;
    public List<WGInspectorRow> Rows = new();
    public List<WGInspectorRow> Pins = new();
    public WGInspectorCardState? Card;
    public List<WGInspectorHistoryRow> History = new();
}

/// <summary>Changes a value.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorChangeRequest : EntityEventArgs
{
    public NetEntity Entity;
    public WGInspectorPath Path = new();
    public WGInspectorOp Op;
    public string Text = string.Empty;

    /// <summary>The key of a new dictionary entry.</summary>
    public string Key = string.Empty;

    /// <summary>Writes no value instead of <see cref="Text"/>.</summary>
    public bool Null;

    /// <summary>What the window showed at the path. An entry of a list is only touched if it still reads so.</summary>
    public string? Expected;
}

/// <summary>Takes back a change.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorUndoRequest : EntityEventArgs
{
    public NetEntity Entity;
    public int Id;
}

/// <summary>Adds or removes a component.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorComponentRequest : EntityEventArgs
{
    public NetEntity Entity;
    public string Component = string.Empty;
    public bool Add;
}

/// <summary>Asks for the components an entity could be given.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorAddableRequest : EntityEventArgs
{
    public NetEntity Entity;
}

/// <summary>The components an entity could be given.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorAddable : EntityEventArgs
{
    public NetEntity Entity;
    public string[] Components = Array.Empty<string>();
}

/// <summary>Presses a card's button.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorCardRequest : EntityEventArgs
{
    public NetEntity Entity;
    public string Component = string.Empty;
    public string Action = string.Empty;
    public string Target = string.Empty;

    /// <summary>The prototype picked, where the button asks for one.</summary>
    public string Prototype = string.Empty;

    /// <summary>The number typed, where the button asks for one.</summary>
    public string Number = string.Empty;
}

/// <summary>Asks which entities a change to many would reach.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorManyRequest : EntityEventArgs
{
    public NetEntity Entity;
    public WGInspectorPath Path = new();
    public WGInspectorScope Scope;
}

/// <summary>The entities a change to many would reach.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorMany : EntityEventArgs
{
    public NetEntity Entity;
    public WGInspectorPath Path = new();
    public WGInspectorScope Scope;
    public List<WGInspectorManyRow> Rows = new();

    /// <summary>How many there are, which can be more than are listed.</summary>
    public int Total;
}

/// <summary>Writes one value to every entity picked from the list.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorManyChangeRequest : EntityEventArgs
{
    public NetEntity Entity;
    public WGInspectorPath Path = new();
    public WGInspectorScope Scope;
    public string Text = string.Empty;
    public bool Null;
    public List<NetEntity> Targets = new();
}

/// <summary>How a request went.</summary>
[Serializable, NetSerializable]
public sealed class WGInspectorResult : EntityEventArgs
{
    public NetEntity Entity;

    /// <summary>The value it was about, to show a refusal on its row.</summary>
    public WGInspectorPath? Path;
    public bool Ok;
    public string Text = string.Empty;
}
