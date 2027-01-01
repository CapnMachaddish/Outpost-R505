using Robust.Shared.GameStates;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>
/// Eyes that see worse the brighter it is while their night vision is on. Something worn that stops flashes stops that, and their night vision with it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGLightBlindEyesComponent : Component
{
    /// <summary>Light the eyes stand before it glares. An ordinary lit room gives about 1, a bright one 2 to 4.</summary>
    [DataField]
    public float Threshold = 1.3f;

    /// <summary>Light at which they are as good as blind.</summary>
    [DataField]
    public float FullLight = 3f;

    /// <summary>Glare added to any light past the threshold.</summary>
    [DataField]
    public float NightVisionGlare = 0.25f;

    /// <summary>The blur full glare gives, out of 6.</summary>
    [DataField]
    public float MaxBlur = 4.5f;

    /// <summary>How much wider full glare makes their shots spread. 1 doubles it.</summary>
    [DataField]
    public float MaxSpread = 2f;

    /// <summary>The widest glare throws a shot, in degrees.</summary>
    [DataField]
    public float MaxAngle = 30f;

    /// <summary>The rise in glare between two checks that sears their eyes, as when the lights come on.</summary>
    [DataField]
    public float SearJump = 0.4f;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    /// <summary>How much the light hurts now, from 0 to 1.</summary>
    [DataField, AutoNetworkedField]
    public float Glare;

    /// <summary>How long after getting them a sudden light passes without a word or a white-out.</summary>
    [DataField]
    public TimeSpan SettleTime = TimeSpan.FromSeconds(5);

    /// <summary>Whether that time is over.</summary>
    [DataField, AutoNetworkedField]
    public bool Settled;

    [ViewVariables]
    public TimeSpan? SettledAt;

    [ViewVariables]
    public TimeSpan NextCheck;
}
