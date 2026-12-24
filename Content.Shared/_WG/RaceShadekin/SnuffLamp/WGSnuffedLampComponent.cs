using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceShadekin.SnuffLamp;

/// <summary>
/// A lamp whose light was drunk: it stays dark until its time is up or someone touches it. Its switch keeps its own
/// setting underneath. It is left out of saved ships, so a lamp never comes back from one dark.
/// </summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent, AutoGenerateComponentPause]
public sealed partial class WGSnuffedLampComponent : Component
{
    /// <summary>When the light comes back. Only the server knows it.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan Until;

    /// <summary>Who put it out, and can't put out another meanwhile. Only the server knows it.</summary>
    [ViewVariables]
    public EntityUid By;
}
