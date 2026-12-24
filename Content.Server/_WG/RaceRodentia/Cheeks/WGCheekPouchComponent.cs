using Content.Shared.Whitelist;

namespace Content.Server._WG.RaceRodentia.Cheeks;

/// <summary>The storage inside a Rodentia's cheeks, and what may not go in.</summary>
[RegisterComponent, Access(typeof(WGCheeksSystem))]
public sealed partial class WGCheekPouchComponent : Component
{
    /// <summary>What never goes in, whether it is the thing itself or somewhere inside it.</summary>
    [DataField(required: true)]
    public EntityWhitelist Blacklist = new();

    /// <summary>The most damage a thing may do as a weapon.</summary>
    [DataField]
    public float MaxDamage = 1f;

    [ViewVariables]
    public EntityUid Body;
}
