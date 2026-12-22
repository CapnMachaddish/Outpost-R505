namespace Content.Server._WG.NpcCrew.Components;

/// <summary>
/// An item that belongs to an NPC crew's ship: a stranger seen picking it up by its fighters is a thief. Not saved, as
/// the crew doesn't come along with an item in a deposit box or a ship copy.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGCrewPropertyComponent : Component
{
    /// <summary>The ship it belongs to.</summary>
    [ViewVariables]
    public EntityUid Grid;

    /// <summary>The crew that owns it.</summary>
    [DataField]
    public string Group = string.Empty;
}
