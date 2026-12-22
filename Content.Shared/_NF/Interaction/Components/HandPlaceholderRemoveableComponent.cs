using Content.Shared._NF.Interaction.Systems;
using Content.Shared._WG.Performance; // WOLFGATE(Performance)
using Robust.Shared.GameStates;

namespace Content.Shared._NF.Interaction.Components;

/// <summary>
/// When an entity with this is removed from a hand, it is replaced with an existing placeholder entity.
/// </summary>
[RegisterComponent, NetworkedComponent, Access(typeof(HandPlaceholderSystem), typeof(WGStaleRefSweepSystem))] // WOLFGATE(Performance): the sweep drops a deleted placeholder
[AutoGenerateComponentState]
public sealed partial class HandPlaceholderRemoveableComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Placeholder;

    /// <summary>
    /// Used to prevent it incorrectly replacing with the placeholder,
    /// when selecting and deselecting a module.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Enabled;
}
