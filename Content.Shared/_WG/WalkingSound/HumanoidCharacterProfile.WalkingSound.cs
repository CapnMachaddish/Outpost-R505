using Content.Shared._WG.WalkingSound;
using Robust.Shared.Prototypes;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>The sound this character's steps make without shoes; validation resets an unknown one to the default.</summary>
    [DataField]
    public ProtoId<WGWalkingSoundPrototype> WalkingSound { get; set; } = WGWalkingSoundRules.Default;

    /// <summary>Copy of this profile with the given walking sound.</summary>
    public HumanoidCharacterProfile WithWalkingSound(ProtoId<WGWalkingSoundPrototype> sound)
    {
        return new(this) { WalkingSound = sound };
    }
}
