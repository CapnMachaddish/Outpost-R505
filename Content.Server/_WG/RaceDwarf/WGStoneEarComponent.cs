using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceDwarf;

/// <summary>A body that can knock on natural rock and hear where the nearest vein out of its sight lies.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGStoneEarComponent : Component
{
    /// <summary>How far away a vein can be heard, in tiles.</summary>
    [DataField]
    public float Range = 14f;

    /// <summary>Veins closer than this are seen anyway. An ore scanner that sees farther counts instead.</summary>
    [DataField]
    public float SightRange = 5f;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    /// <summary>The wait after a knock, from when it is done.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(20);

    /// <summary>The wait from the start of any knock, finished or not.</summary>
    [DataField]
    public TimeSpan StartCooldown = TimeSpan.FromSeconds(5);

    /// <summary>What can be in the hand to knock with, besides nothing.</summary>
    [DataField]
    public ProtoId<TagPrototype> KnockTag = "Pickaxe";

    /// <summary>The knock, which gives the dwarf away.</summary>
    [DataField]
    public SoundSpecifier KnockSound = new SoundPathSpecifier("/Audio/Items/Mining/pickaxe.ogg");

    /// <summary>How far off anyone can hear it, in tiles.</summary>
    [DataField]
    public float KnockHeard = 10f;

    /// <summary>When the dwarf can knock again.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextKnock;
}
