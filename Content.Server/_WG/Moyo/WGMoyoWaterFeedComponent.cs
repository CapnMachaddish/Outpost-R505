using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Moyo;

/// <summary>
/// A suit that keeps a Moyo's membrane wet: worn as outer clothing by a body with a sealed membrane, it tops the
/// wearer's thirst up to the Okay line from the water vapour in the gas tanks it holds (its tank storage first, then
/// the suit storage slot), for as long as any is left. Driven by WGMoyoWaterFeedSystem.
/// </summary>
[RegisterComponent, Access(typeof(WGMoyoWaterFeedSystem))]
public sealed partial class WGMoyoWaterFeedComponent : Component
{
    /// <summary>
    /// Thirst a mole of water vapour gives. A mole of water is 18 u, and a unit drunk is worth 8 thirst (Water's
    /// SatiateThirst gives 4 a metabolism tick, at the default 0.5 u a tick).
    /// </summary>
    [DataField]
    public float ThirstPerMole = 144f;

    /// <summary>The most thirst it gives a second, enough to outrun a sealed membrane's drain.</summary>
    [DataField]
    public float ThirstPerSecond = 2f;

    /// <summary>Time between feeds.</summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(1);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextFeed;
}
