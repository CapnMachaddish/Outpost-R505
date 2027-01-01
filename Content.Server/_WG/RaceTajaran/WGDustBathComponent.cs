using Content.Shared._WG.RaceTajaran;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceTajaran;

/// <summary>Fur that is cleaned and dried by rolling in snow, sand or ash.</summary>
[RegisterComponent, Access(typeof(WGDustBathSystem))]
public sealed partial class WGDustBathComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionDustBath";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(8);

    /// <summary>The wait after a finished bath. One that is broken off starts none.</summary>
    [DataField]
    public TimeSpan Wait = TimeSpan.FromMinutes(5);

    [ViewVariables]
    public TimeSpan NextBath;

    /// <summary>How long the body looks dusted afterwards. It changes nothing else.</summary>
    [DataField]
    public TimeSpan DustedFor = TimeSpan.FromMinutes(1);

    /// <summary>Kelvin a roll in the snow takes off hot skin, and seconds to close two thirds of a hot core's gap to it. Never under normal.</summary>
    [DataField]
    public float SkinCooling = 10f;

    [DataField]
    public float CoreCoolSeconds = 10f;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/plant_rustle.ogg", AudioParams.Default.WithVolume(-4f));

    [ViewVariables]
    public ProtoId<WGDustGroundPrototype>? Dusted;

    [ViewVariables]
    public TimeSpan DustedUntil;

    /// <summary>The mark of the last bath, so each body leaves one at most.</summary>
    [ViewVariables]
    public (EntityUid Ground, uint Decal)? Mark;
}