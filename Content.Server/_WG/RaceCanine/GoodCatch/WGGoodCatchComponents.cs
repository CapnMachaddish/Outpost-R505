using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceCanine.GoodCatch;

/// <summary>A mouth that snaps small things out of the air, carries one of them and brings it back.</summary>
[RegisterComponent, Access(typeof(WGGoodCatchSystem))]
public sealed partial class WGGoodCatchComponent : Component
{
    public const string ContainerId = "wg_canine_mouth";

    [DataField]
    public EntProtoId Action = "WGActionGoodCatch";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>How long after the key a flying thing can still be caught.</summary>
    [DataField]
    public TimeSpan Window = TimeSpan.FromSeconds(0.5);

    /// <summary>What a mouth can hold, before <see cref="Blacklist"/>.</summary>
    [DataField(required: true)]
    public EntityWhitelist Whitelist = new();

    /// <summary>What it never takes: weapons, explosives and medicine.</summary>
    [DataField(required: true)]
    public EntityWhitelist Blacklist = new();

    /// <summary>The most damage a thing may do as a weapon.</summary>
    [DataField]
    public float MaxDamage = 1f;

    /// <summary>How close to the one who threw it a thing has to be dropped to count as brought back, in tiles.</summary>
    [DataField]
    public float ReturnRange = 2f;

    /// <summary>How long someone else takes to get a thing out of this mouth.</summary>
    [DataField]
    public TimeSpan TakeDelay = TimeSpan.FromSeconds(2);

    [DataField]
    public SoundSpecifier CatchSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg");

    [ViewVariables]
    public TimeSpan SnapUntil;

    [ViewVariables]
    public ContainerSlot? Mouth;
}

/// <summary>A small thing thrown with a Canine around, and who threw it.</summary>
[RegisterComponent, Access(typeof(WGGoodCatchSystem))]
public sealed partial class WGFetchComponent : Component
{
    [ViewVariables]
    public EntityUid Thrower;

    [ViewVariables]
    public TimeSpan Until;
}
