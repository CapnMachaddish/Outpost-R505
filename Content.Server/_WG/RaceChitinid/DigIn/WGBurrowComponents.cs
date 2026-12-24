using Content.Server.Atmos;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceChitinid.DigIn;

/// <summary>A body that can dig a burrow with its bare hands.</summary>
[RegisterComponent]
public sealed partial class WGBurrowDiggerComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionDigIn";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField]
    public EntProtoId Burrow = "WGBurrow";

    [DataField]
    public TimeSpan DigTime = TimeSpan.FromSeconds(30);

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Items/shovel_dig.ogg");

    /// <summary>The burrow of a digger nobody is playing. A player's is kept by player instead.</summary>
    [ViewVariables]
    public EntityUid? Own;
}

/// <summary>A mound of earth with a hole in it, and room inside for its digger and one friend.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGBurrowComponent : Component
{
    public const string ContainerId = "wg-burrow";

    [ViewVariables]
    public Container Inside = default!;

    /// <summary>The body that dug it.</summary>
    [ViewVariables]
    public EntityUid Digger;

    /// <summary>The player that dug it, in any body. Null if nobody was playing the digger.</summary>
    [ViewVariables]
    public NetUserId? Player;

    /// <summary>Who the digger has let in. They can come and go.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Guests = new();

    /// <summary>How many besides the digger fit in at once.</summary>
    [DataField]
    public int Friends = 1;

    /// <summary>How long climbing in takes, and climbing out.</summary>
    [DataField]
    public TimeSpan ClimbTime = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan ShovelTime = TimeSpan.FromSeconds(5);

    /// <summary>The damage a single blow has to do to break it open.</summary>
    [DataField]
    public FixedPoint2 HardBlow = 10;

    /// <summary>How long it stands with nobody in it.</summary>
    [DataField]
    public TimeSpan EmptyTime = TimeSpan.FromMinutes(20);

    /// <summary>When it falls in, unless someone is in it.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan FallsAt;

    /// <summary>The question a digger gets when someone else wants in.</summary>
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGBurrowVisitor";

    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    /// <summary>How far from the burrow its digger can still be asked.</summary>
    [DataField]
    public float AskRange = 5f;

    /// <summary>The air inside: that of the world, no colder and no hotter than the earth round it.</summary>
    [ViewVariables]
    public GasMixture Air = new(Volume);

    /// <summary>Litres of air in a burrow.</summary>
    public const float Volume = 400f;

    [DataField]
    public float Coldest = Atmospherics.T20C;

    [DataField]
    public float Hottest = 303.15f;

    /// <summary>Actions that count as an interaction and still work inside, because they stay on the body or its clothes.</summary>
    [DataField]
    public HashSet<EntProtoId> AllowedActions = new();

    /// <summary>Actions that count as no interaction and still don't work inside, because they reach out of it.</summary>
    [DataField]
    public HashSet<EntProtoId> RefusedActions = new();

    /// <summary>Who is being let in at this moment. Nobody else gets in, however they try.</summary>
    [ViewVariables]
    public EntityUid? Entering;
}

/// <summary>Someone in a burrow, who can do nothing to what is outside it.</summary>
[RegisterComponent]
public sealed partial class WGInBurrowComponent : Component
{
    [ViewVariables]
    public EntityUid Burrow;

    [ViewVariables]
    public DoAfterId? Leaving;
}

/// <summary>Someone who has asked to be let into a burrow.</summary>
[RegisterComponent]
public sealed partial class WGBurrowVisitorComponent : Component
{
    [ViewVariables]
    public EntityUid Burrow;
}
