using Robust.Shared.Audio;

namespace Content.Server._WG.RaceTajaran;

/// <summary>Claws that scratch caravan signs, and eyes that read them whatever languages the body speaks.</summary>
[RegisterComponent, Access(typeof(WGCaravanSignSystem))]
public sealed partial class WGCaravanScratcherComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(4);

    /// <summary>One more than this many signs fades the oldest.</summary>
    [DataField]
    public int MaxSigns = 5;

    /// <summary>Whether new signs carry the scratcher's clan name.</summary>
    [ViewVariables]
    public bool SignsName;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/metal_scrape1.ogg", AudioParams.Default.WithVolume(-8f));

    /// <summary>The signs of a scratcher nobody is playing. A player's are kept by player instead.</summary>
    public readonly List<EntityUid> Signs = new();
}