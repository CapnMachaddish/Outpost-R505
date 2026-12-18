using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>What <see cref="MobFaceOperator"/> turns the mob to face.</summary>
public enum MobFace : byte
{
    /// <summary>The hostile, or else the alert.</summary>
    Alert,

    /// <summary>The threat a wary mob watches.</summary>
    Wary,

    /// <summary>Near where the hostile was last seen, off by up to <see cref="MobFaceOperator.Step"/> degrees.</summary>
    Guard,

    /// <summary>A point the mob glances at, alone or following an ally's glance.</summary>
    Glance,

    /// <summary>The danger a fleeing mob has run far enough from, or with <see cref="MobFaceOperator.Cornered"/> one out of sight.</summary>
    Safe,

    /// <summary>The origin of the mob's search.</summary>
    SearchOrigin,
}

/// <summary>Turn toward the selected direction or target.</summary>
public sealed partial class MobFaceOperator : MobOperator, INumobRequirements
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IRobustRandom _random = default!;
    private MobMoraleSystem _morale = default!;
    private MobSearchSystem _search = default!;
    private MobSensesSystem _senses = default!;
    private MobWarySystem _wary = default!;
    private SharedTransformSystem _transform = default!;

    /// <summary>What the mob faces.</summary>
    [DataField(required: true)]
    public MobFace What;

    /// <summary>Blackboard key of the angle to face.</summary>
    [DataField]
    public string RotateKey = NumobBlackboard.RotateTarget;

    /// <summary>With <see cref="MobFace.Guard"/>, the most degrees the facing is off the last seen position.</summary>
    [DataField]
    public float Step;

    /// <summary>With <see cref="MobFace.Safe"/>, face the danger at any distance while it is out of sight, for a mob with nowhere to run.</summary>
    [DataField]
    public bool Cornered;

    /// <summary>With <see cref="MobFace.Glance"/>, blackboard key of the point glanced at.</summary>
    [DataField]
    public string GlanceKey = "GlancePoint";

    /// <summary>With <see cref="MobFace.Glance"/>, blackboard key set when the glance follows an ally's.</summary>
    [DataField]
    public string GlanceFollowKey = "GlanceFollow";

    public void GetRequirements(List<Type> required)
    {
        required.Add(What switch
        {
            MobFace.Wary => typeof(MobWaryComponent),
            MobFace.Safe => typeof(MobMoraleComponent),
            MobFace.SearchOrigin => typeof(MobSearchComponent),
            _ => typeof(MobSensesComponent),
        });
    }

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _morale = sysManager.GetEntitySystem<MobMoraleSystem>();
        _search = sysManager.GetEntitySystem<MobSearchSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
        _wary = sysManager.GetEntitySystem<MobWarySystem>();
        _transform = sysManager.GetEntitySystem<SharedTransformSystem>();
    }

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return Task.FromResult(What switch
        {
            MobFace.Alert => FaceAlert(owner),
            MobFace.Wary => FaceWary(owner),
            MobFace.Guard => FaceGuard(owner),
            MobFace.Glance => FaceGlance(owner),
            MobFace.Safe => FaceSafe(owner),
            _ => FaceSearchOrigin(owner),
        });
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        if (What != MobFace.Glance)
            return;

        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (blackboard.TryGetValue<MapCoordinates>(GlanceKey, out var point, _entManager))
            _senses.StartGlance(owner, point, blackboard.GetValueOrDefault<bool>(GlanceFollowKey, _entManager));
    }

    private (bool Valid, Dictionary<string, object>? Effects) FaceAlert(EntityUid owner)
    {
        var own = _transform.GetMapCoordinates(owner);
        MapCoordinates point;
        if (_senses.Sense(owner) is { Hostile: not null } senses)
            point = _transform.ToMapCoordinates(senses.HostilePosition, false);
        else if (!_senses.TryGetAlert(owner, out point, out _))
            return (false, null);

        return point.MapId == own.MapId ? Face(own, point) : (false, null);
    }

    private (bool Valid, Dictionary<string, object>? Effects) FaceWary(EntityUid owner)
    {
        var own = _transform.GetMapCoordinates(owner);
        if (!_wary.TryGetThreat(owner, out var threat) || threat.MapId != own.MapId)
            return (false, null);

        return Face(own, threat);
    }

    private (bool Valid, Dictionary<string, object>? Effects) FaceGuard(EntityUid owner)
    {
        var own = _transform.GetMapCoordinates(owner);
        var senses = _entManager.GetComponent<MobSensesComponent>(owner);
        var lastSeen = _transform.ToMapCoordinates(senses.LastSeenPosition, false);
        if (lastSeen.MapId != own.MapId)
            return (false, null);

        return Face((lastSeen.Position - own.Position).ToWorldAngle() + Angle.FromDegrees(_random.NextFloat(-Step, Step)));
    }

    private (bool Valid, Dictionary<string, object>? Effects) FaceGlance(EntityUid owner)
    {
        if (_entManager.HasComponent<NPCSteeringComponent>(owner) || !_senses.TryGlance(owner, out var point, out var follow))
            return (false, null);

        return (true, new Dictionary<string, object>
        {
            { RotateKey, (point.Position - _transform.GetMapCoordinates(owner).Position).ToWorldAngle() },
            { GlanceKey, point },
            { GlanceFollowKey, follow },
        });
    }

    private (bool Valid, Dictionary<string, object>? Effects) FaceSafe(EntityUid owner)
    {
        var held = Cornered ? _senses.Sense(owner) is not { HostileVisible: true } : _morale.IsSafe(owner);
        if (!held || !_morale.TryGetFleeFrom(owner, out var from))
            return (false, null);

        return Face(_transform.GetMapCoordinates(owner), from);
    }

    private (bool Valid, Dictionary<string, object>? Effects) FaceSearchOrigin(EntityUid owner)
    {
        var search = _entManager.GetComponent<MobSearchComponent>(owner);
        var own = _transform.GetMapCoordinates(owner);
        if (!_search.TryGetSearch((owner, search), out var state))
            return (false, null);

        var origin = _transform.ToMapCoordinates(state.Origin, false);
        return own.MapId == origin.MapId ? Face(own, origin) : (false, null);
    }

    private (bool Valid, Dictionary<string, object>? Effects) Face(MapCoordinates own, MapCoordinates point)
    {
        return Face((point.Position - own.Position).ToWorldAngle());
    }

    private (bool Valid, Dictionary<string, object>? Effects) Face(Angle angle)
    {
        return (true, new Dictionary<string, object>
        {
            { RotateKey, angle },
        });
    }
}
