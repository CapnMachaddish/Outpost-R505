using Robust.Shared.Audio;

namespace Content.Server._WG.RaceCanine.StandGuard;

/// <summary>Can stand guard over a door or a person. The keeping still and the hearing are its WGVigil's.</summary>
[RegisterComponent, Access(typeof(WGStandGuardSystem))]
public sealed partial class WGStandGuardComponent : Component
{
    /// <summary>How close to what it guards it has to be, in tiles.</summary>
    [DataField]
    public float Range = 2f;

    /// <summary>How far a warning bark reaches those it guards with, in tiles.</summary>
    [DataField]
    public float WarnRange = 20f;

    /// <summary>How long before steps from the same side are told of again.</summary>
    [DataField]
    public TimeSpan CueAgain = TimeSpan.FromSeconds(5);

    /// <summary>How long between two warnings.</summary>
    [DataField]
    public TimeSpan WarnAgain = TimeSpan.FromSeconds(5);

    /// <summary>The cue that only the guard hears.</summary>
    [DataField]
    public SoundSpecifier Cue = new SoundCollectionSpecifier("VulpkaninGrowls", AudioParams.Default.WithVolume(-10f));

    [ViewVariables]
    public EntityUid? Guarded;

    /// <summary>The side steps were last heard from.</summary>
    [ViewVariables]
    public Direction? Heard;

    [ViewVariables]
    public TimeSpan NextCue;

    [ViewVariables]
    public TimeSpan NextWarning;
}
