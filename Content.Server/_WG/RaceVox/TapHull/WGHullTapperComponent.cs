using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceVox.TapHull;

/// <summary>Knocks on walls and shut doors, and hears what is behind them.</summary>
[RegisterComponent, Access(typeof(WGTapHullSystem))]
public sealed partial class WGHullTapperComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionTapHull";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>How long it listens, standing still.</summary>
    [DataField]
    public TimeSpan Listen = TimeSpan.FromSeconds(3);

    /// <summary>How far the knock is heard, in tiles, on both sides.</summary>
    [DataField]
    public float KnockRange = 7f;

    [DataField]
    public SoundSpecifier Knock = new SoundCollectionSpecifier("MetalThud");
}
