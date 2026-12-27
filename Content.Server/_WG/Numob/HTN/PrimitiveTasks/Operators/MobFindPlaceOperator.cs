using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Reserve the nearest available place of the requested kind.</summary>
[NumobRequires]
public sealed partial class MobFindPlaceOperator : MobReservationOperator
{
    private MobPlacesSystem _places = default!;

    /// <summary>The kind of place to find.</summary>
    [DataField(required: true)]
    public ProtoId<MobPlaceKindPrototype> Kind;

    /// <summary>Only places within this many metres; zero takes any on the grid.</summary>
    [DataField]
    public float Range;

    /// <summary>Only places that also pass this whitelist.</summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>Blackboard key the place goes in.</summary>
    [DataField, NumobKey(true)]
    public string Key = NumobBlackboard.Place;

    /// <summary>Blackboard key the place's coordinates go in.</summary>
    [DataField, NumobKey(true)]
    public string CoordinatesKey = NumobBlackboard.PlaceCoordinates;

    /// <summary>Whether other mobs leave the place alone while the plan runs.</summary>
    [DataField]
    public bool Claim = true;

    /// <summary>What the claim is for.</summary>
    [DataField]
    public MobClaimPurpose ClaimPurpose = MobClaimPurpose.None;

    /// <summary>Seconds before looking again after finding nothing.</summary>
    [DataField]
    public float Retry = 10f;

    protected override string TargetKey => Key;
    protected override bool Reserve => Claim;
    protected override MobClaimPurpose Purpose => ClaimPurpose;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _places = sysManager.GetEntitySystem<MobPlacesSystem>();
    }

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_places.TryFindPlace(owner, Kind, Range, out var place, Whitelist))
        {
            HoldRetry(owner, TimeSpan.FromSeconds(Retry));
            return Task.FromResult<(bool, Dictionary<string, object>?)>((false, null));
        }

        var effects = new Dictionary<string, object>
        {
            { Key, place },
            { CoordinatesKey, EntManager.GetComponent<TransformComponent>(place).Coordinates },
        };
        return Task.FromResult<(bool, Dictionary<string, object>?)>((true, effects));
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        blackboard.Remove<EntityUid>(Key);
    }
}
