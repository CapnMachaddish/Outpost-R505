using Content.Shared._WG.CustomItems;

namespace Content.Server._WG.CustomItems;

/// <summary>
/// What a player wrote on this item. The item keeps its own name everywhere, and the component is server only: clients
/// read it in the examine text they are sent, never in the entity's state.
/// </summary>
[RegisterComponent, Access(typeof(WGCustomItemSystem))]
public sealed partial class WGCustomItemComponent : Component
{
    [DataField]
    public string? CustomName;

    [DataField]
    public string? CustomDescription;
}

/// <summary>On a character: the custom items it spawned with, for the admin log and the admin verb.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGCustomItemSystem))]
public sealed partial class WGCustomItemOwnerComponent : Component
{
    [ViewVariables]
    public List<EntityUid> Items = new();

    /// <summary>What to log once a player is in the body; gear is put on before that.</summary>
    public List<WGCustomItemNote> Pending = new();
}

/// <summary>One item to log: what it is, what was written on it, and whether that was refused.</summary>
public sealed record WGCustomItemNote(EntityUid Uid, WGCustomItemLine Line, bool Refused);
