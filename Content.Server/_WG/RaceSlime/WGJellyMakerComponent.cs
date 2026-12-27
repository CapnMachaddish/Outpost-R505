using Content.Shared.FixedPoint;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceSlime;

/// <summary>A body that can set food it carries inside in its own jelly.</summary>
[RegisterComponent]
public sealed partial class WGJellyMakerComponent : Component
{
    [DataField]
    public TimeSpan SetTime = TimeSpan.FromMinutes(4);

    /// <summary>How much of its slime goes into each piece.</summary>
    [DataField]
    public FixedPoint2 Slime = 5;

    /// <summary>What each piece costs in hunger. The slime in it feeds an eater for less than this.</summary>
    [DataField]
    public float Hunger = 5f;

    /// <summary>The share of its slime a body has to have to give any.</summary>
    [DataField]
    public float MinSlime = 0.8f;

    /// <summary>What sets in jelly as it is.</summary>
    [DataField]
    public List<ProtoId<TagPrototype>> Sets = new();

    /// <summary>What sets only once it is cooked, and the tag that says it is.</summary>
    [DataField]
    public ProtoId<TagPrototype> Meat = "Meat";

    [DataField]
    public ProtoId<TagPrototype> Cooked = "Cooked";

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Voice/Slime/slime_squish.ogg");

    /// <summary>Whether the owner has been told that food can be set in jelly.</summary>
    [ViewVariables]
    public bool Hinted;
}

/// <summary>Food that is being set in jelly, for as long as it stays inside its maker.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGSettingInJellyComponent : Component
{
    [ViewVariables]
    public EntityUid Maker;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan DoneAt;
}
