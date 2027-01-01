using Content.Shared.Buckle.Components;
using Content.Shared.Whitelist;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;

/// <summary>Find the nearest empty, fixed seat, from the <c>WGPlaceSeat</c> list when <c>place</c> names it.</summary>
[NumobRequires]
public sealed partial class MobFindSeatOperator : MobFindOperator
{
    private EntityWhitelistSystem _whitelist = default!;

    /// <summary>Seats that pass this are left out, such as beds and operating tables.</summary>
    [DataField]
    public EntityWhitelist? Blacklist;

    /// <summary>Seats with something that passes this close by are left out, such as a shuttle console's or a gun's seat.</summary>
    [DataField]
    public EntityWhitelist? AvoidNear;

    /// <summary>How close to the seat <see cref="AvoidNear"/> counts.</summary>
    [DataField]
    public float AvoidRange = 1.5f;

    private readonly HashSet<EntityUid> _near = new();

    public MobFindSeatOperator()
    {
        Key = NumobBlackboard.Seat;
        CoordinatesKey = NumobBlackboard.SeatCoordinates;
        Claim = true;
        ClaimPurpose = MobClaimPurpose.Sitting;
    }

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _whitelist = sysManager.GetEntitySystem<EntityWhitelistSystem>();
    }

    protected override IEnumerable<EntityUid> Candidates(EntityUid owner, TransformComponent xform, MapCoordinates origin)
    {
        return InRange<StrapComponent>(origin, MobFindPlacement.Anchored);
    }

    protected override bool Accept(EntityUid owner, EntityUid candidate, TransformComponent xform)
    {
        if (!xform.Anchored || !EntManager.TryGetComponent<StrapComponent>(candidate, out var strap) || !strap.Enabled
            || strap.Position != StrapPosition.Stand || _whitelist.IsWhitelistPass(Blacklist, candidate))
            return false;

        foreach (var sitter in strap.BuckledEntities)
        {
            if (sitter != owner)
                return false;
        }

        return AvoidNear == null || !Near(candidate, xform);
    }

    /// <summary>Whether something <see cref="AvoidNear"/> names stands within <see cref="AvoidRange"/> of the seat.</summary>
    private bool Near(EntityUid seat, TransformComponent xform)
    {
        _near.Clear();
        Lookup.GetEntitiesInRange(xform.Coordinates, AvoidRange, _near, LookupFlags.Static | LookupFlags.Approximate);
        foreach (var near in _near)
        {
            if (near != seat && _whitelist.IsWhitelistPass(AvoidNear, near))
                return true;
        }

        return false;
    }
}
