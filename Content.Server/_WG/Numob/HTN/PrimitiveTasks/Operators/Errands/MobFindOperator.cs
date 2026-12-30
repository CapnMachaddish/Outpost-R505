using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;

/// <summary>
/// Finds the nearest thing of some kind for the mob to walk to and puts it and its position on the blackboard. A find
/// that claims its target keeps other mobs' finds off it until the plan ends.
/// </summary>
public abstract partial class MobFindOperator : MobReservationOperator
{
    protected SharedTransformSystem Xform = default!;
    protected EntityLookupSystem Lookup = default!;
    private NumobSystem _numob = default!;

    /// <summary>
    /// How far round the origin this plan's lookup reaches: <see cref="Range"/>, or the whole ship the mob stands on.
    /// Planning runs one find at a time, so it is set per plan.
    /// </summary>
    protected float SearchRadius;

    /// <summary>How far away, in tiles, the thing may be.</summary>
    [DataField]
    public float Range = 40f;

    /// <summary>Blackboard key of a position to measure from instead of the mob's own.</summary>
    [DataField, NumobKey(false)]
    public string? NearKey;

    /// <summary>Only things on the grid the mob stands on.</summary>
    [DataField]
    public bool SameGrid = true;

    /// <summary>Claims the thing while the plan runs, so no other mob's find picks it.</summary>
    [DataField]
    public bool Claim;

    /// <summary>The longest a claim lasts, should the plan never end.</summary>
    [DataField]
    public TimeSpan ClaimTime = TimeSpan.FromMinutes(3);

    /// <summary>What the claim is for.</summary>
    [DataField]
    public MobClaimPurpose ClaimPurpose = MobClaimPurpose.None;

    /// <summary>
    /// A kind of known place (<see cref="MobPlacesSystem"/>) to take candidates from, out of its cached list for the
    /// grid, instead of a lookup around the mob. Null: the node's own lookup.
    /// </summary>
    [DataField]
    public ProtoId<MobPlaceKindPrototype>? Place;

    /// <summary>How long the mob waits to look again after it found nothing, held back per find node.</summary>
    [DataField]
    public TimeSpan Retry = TimeSpan.FromSeconds(2);

    /// <summary>Blackboard key the found thing goes in. Not <see cref="NumobBlackboard.Target"/>, which the senses overwrite.</summary>
    [DataField]
    public string Key = NumobBlackboard.ErrandTarget;

    /// <summary>Blackboard key the found thing's position goes in.</summary>
    [DataField]
    public string CoordinatesKey = NumobBlackboard.ErrandTargetCoordinates;

    protected override string TargetKey => Key;
    protected override bool Reserve => Claim;
    protected override TimeSpan? Duration => ClaimTime;
    protected override MobClaimPurpose Purpose => ClaimPurpose;
    private MobPlacesSystem _places = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        Xform = sysManager.GetEntitySystem<SharedTransformSystem>();
        Lookup = sysManager.GetEntitySystem<EntityLookupSystem>();
        _places = sysManager.GetEntitySystem<MobPlacesSystem>();
        _numob = sysManager.GetEntitySystem<NumobSystem>();
    }

    /// <summary>Lookup flags that find things with the placement and skip what can't have it.</summary>
    public static LookupFlags FlagsFor(MobFindPlacement placement)
    {
        return placement switch
        {
            MobFindPlacement.Loose => LookupFlags.Approximate | LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Sensors,
            MobFindPlacement.Anchored => LookupFlags.Approximate | LookupFlags.Static | LookupFlags.Sundries | LookupFlags.Sensors,
            _ => LookupFlags.Approximate | LookupFlags.Uncontained,
        };
    }

    /// <summary>The entities with <typeparamref name="T"/> within <see cref="SearchRadius"/> of the origin.</summary>
    protected IEnumerable<EntityUid> InRange<T>(MapCoordinates origin, MobFindPlacement placement = MobFindPlacement.Any)
        where T : IComponent
    {
        var found = new HashSet<Entity<T>>();
        Lookup.GetEntitiesInRange(origin, SearchRadius, found, FlagsFor(placement));
        foreach (var (uid, _) in found)
        {
            yield return uid;
        }
    }

    /// <summary>Every thing that might do near the origin, before distance, grid and claims are checked.</summary>
    protected abstract IEnumerable<EntityUid> Candidates(EntityUid owner, TransformComponent xform, MapCoordinates origin);

    /// <summary>Whether a thing in range that nobody else has claimed will do.</summary>
    protected virtual bool Accept(EntityUid owner, EntityUid candidate, TransformComponent xform)
    {
        return true;
    }

    /// <summary>Adds what else the plan should know about the thing found.</summary>
    protected virtual void AddEffects(EntityUid owner, EntityUid found, Dictionary<string, object> effects)
    {
    }

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var xform = EntManager.GetComponent<TransformComponent>(owner);
        var origin = Xform.GetMapCoordinates(owner, xform);
        var lookFrom = origin;
        SearchRadius = Range;
        EntityUid? ship = null;
        if (NearKey != null && blackboard.TryGetValue<EntityCoordinates>(NearKey, out var near, EntManager)
            && near.IsValid(EntManager))
        {
            origin = Xform.ToMapCoordinates(near);
            lookFrom = origin;
        }
        // Aboard a ship the whole ship is searched, nearest first.
        else if (_numob.TryGetShipReach(owner, out var onShip, out var centre, out var radius))
        {
            ship = onShip;
            lookFrom = centre;
            SearchRadius = radius;
        }

        EntityUid? best = null;
        var distance = ship != null ? float.MaxValue : Range * Range;

        // The thing a running plan is already going for stays the pick while it will still do.
        if (blackboard.TryGetValue<EntityUid>(Key, out var current, EntManager)
            && Usable(owner, current, xform, origin, distance, ship, out _))
        {
            best = current;
        }
        else
        {
            var candidates = Place is { } place ? _places.PlacesFor(owner, place) : Candidates(owner, xform, lookFrom);
            foreach (var candidate in candidates)
            {
                if (!Usable(owner, candidate, xform, origin, distance, ship, out var squared))
                    continue;

                best = candidate;
                distance = squared;
            }
        }

        if (best is not { } found)
        {
            HoldRetry(owner, Retry);
            return Task.FromResult<(bool, Dictionary<string, object>?)>((false, null));
        }

        var effects = new Dictionary<string, object>
        {
            { Key, found },
            { CoordinatesKey, EntManager.GetComponent<TransformComponent>(found).Coordinates },
        };
        AddEffects(owner, found, effects);
        return Task.FromResult<(bool, Dictionary<string, object>?)>((true, effects));
    }

    private bool Usable(EntityUid owner, EntityUid candidate, TransformComponent ownerXform, MapCoordinates origin,
        float within, EntityUid? ship, out float squared)
    {
        squared = 0f;
        if (candidate == owner || !EntManager.TryGetComponent<TransformComponent>(candidate, out var xform)
            || EntManager.Deleted(candidate))
            return false;

        if ((SameGrid || ship != null) && (ownerXform.GridUid == null || xform.GridUid != ownerXform.GridUid))
            return false;

        var at = Xform.GetMapCoordinates(candidate, xform);
        if (at.MapId != origin.MapId)
            return false;

        squared = (at.Position - origin.Position).LengthSquared();
        return squared < within && Errands.Free(owner, candidate) && Accept(owner, candidate, xform);
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        blackboard.Remove<EntityUid>(Key);
    }
}
