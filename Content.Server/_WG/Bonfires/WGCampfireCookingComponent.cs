using Robust.Shared.Audio;

namespace Content.Server._WG.Bonfires;

/// <summary>A fire that cooks raw meat held over it while it burns.</summary>
[RegisterComponent]
public sealed partial class WGCampfireCookingComponent : Component
{
    /// <summary>How long one piece takes.</summary>
    [DataField]
    public TimeSpan CookTime = TimeSpan.FromSeconds(8);

    [DataField]
    public SoundSpecifier? CookedSound = new SoundPathSpecifier("/Audio/Effects/sizzle.ogg");
}
