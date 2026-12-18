using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.GameTicking;
using Content.Shared.Whitelist;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Knows the idle spots of a grid, such as fires, chairs and beds, and which mob uses which. The list of each kind
/// is made once per grid, the first time one of its mobs looks for a spot.
/// </summary>
public sealed partial class MobSpotSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const int ListCap = 96;
    private const float ClaimGrace = 5f;

    /// <summary>How long a mob may take to reach a spot before its seat is given up.</summary>
    private static readonly TimeSpan WalkTime = TimeSpan.FromSeconds(60);

    private readonly Dictionary<(EntityUid Grid, string Key), List<EntityUid>> _spots = new();
    private readonly Dictionary<EntityUid, List<(EntityUid Mob, TimeSpan Until)>> _users = new();
    private readonly Dictionary<EntityUid, (EntityUid Spot, MobSpotUse Use)> _claims = new();
    private readonly List<(EntityUid Spot, MobSpotUse Use)> _free = new();
    private readonly List<(EntityUid Grid, string Key)> _gone = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _spots.Clear();
        _users.Clear();
        _claims.Clear();
    }

    /// <summary>
    /// Picks a random free spot on the grid in the mob's range, and inside its leash for a mob with a home area.
    /// Rest picks only spots to lie in.
    /// </summary>
    public bool TryPick(Entity<MobHauntComponent> ent, EntityUid grid, MapCoordinates own, bool rest,
        out EntityUid spot, out MobSpotUse use)
    {
        spot = default;
        use = default!;
        var now = _timing.CurTime;
        // A mob with a home area leaves the spots outside its leash to its neighbours.
        var inArea = TryComp<MobLeashComponent>(ent, out var leash) && leash.Area;
        _free.Clear();
        foreach (var kind in ent.Comp.Uses)
        {
            if (kind.Pose == MobSpotPose.Lie != rest)
                continue;

            foreach (var uid in GetSpots(grid, kind))
            {
                if (uid == ent.Comp.LastSpot && now < ent.Comp.LastSpotUntil
                    || !TryComp(uid, out TransformComponent? xform)
                    || xform.ParentUid != grid
                    || kind.Pose != MobSpotPose.Stand
                        && (!xform.Anchored || !TryComp<StrapComponent>(uid, out var strap)
                            || strap.BuckledEntities.Count > 0)
                    || Users(uid, now) >= kind.Seats)
                    continue;

                var position = _transform.GetMapCoordinates(uid, xform);
                if (position.MapId == own.MapId
                    && (position.Position - own.Position).Length() <= ent.Comp.Range
                    && (!inArea || _ai.IsInsideLeash(ent, grid, position)))
                    _free.Add((uid, kind));
            }
        }

        if (_free.Count == 0)
            return false;

        (spot, use) = _random.Pick(_free);
        return true;
    }

    /// <summary>Takes a seat at the spot for the walk there. False when the spot filled up first.</summary>
    public bool Claim(Entity<MobHauntComponent> ent, EntityUid spot)
    {
        Release(ent);
        var now = _timing.CurTime;
        foreach (var use in ent.Comp.Uses)
        {
            if (use.Key == null || !_spots.TryGetValue((Transform(spot).ParentUid, use.Key), out var list)
                || !list.Contains(spot))
                continue;

            if (Users(spot, now) >= use.Seats)
                return false;

            if (!_users.TryGetValue(spot, out var users))
                _users[spot] = users = new List<(EntityUid, TimeSpan)>();

            users.Add((ent, now + WalkTime));
            _claims[ent] = (spot, use);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Starts using the claimed spot: sits or lies down where the spot asks for it, and a mob lying down rests.
    /// Gives how long the mob stays, in seconds.
    /// </summary>
    public bool Use(EntityUid uid, out float stay)
    {
        stay = 0f;
        if (!_claims.TryGetValue(uid, out var claim) || !Exists(claim.Spot))
        {
            Leave(uid);
            return false;
        }

        var (spot, use) = claim;
        if (use.Pose != MobSpotPose.Stand && !_buckle.TryBuckle(uid, uid, spot, popup: false))
        {
            Leave(uid);
            return false;
        }

        stay = _random.NextFloat(use.StayMin, MathF.Max(use.StayMin, use.StayMax));
        var until = _timing.CurTime + TimeSpan.FromSeconds(stay + ClaimGrace);
        var users = _users[spot];
        for (var i = 0; i < users.Count; i++)
        {
            if (users[i].Mob == uid)
                users[i] = (uid, until);
        }

        if (use.Pose == MobSpotPose.Lie && TryComp<MobSensesComponent>(uid, out var senses))
        {
            senses.Resting = true;
            senses.RestWakeAt = TimeSpan.Zero;
        }

        return true;
    }

    /// <summary>The spot the mob holds a seat at.</summary>
    public bool TryGetSpot(EntityUid uid, out EntityUid spot)
    {
        spot = default;
        if (!_claims.TryGetValue(uid, out var claim))
            return false;

        spot = claim.Spot;
        return true;
    }

    /// <summary>
    /// Gets the mob up and frees its seat. The mob stays away from that spot for the spot's cooldown.
    /// </summary>
    public void Leave(EntityUid uid)
    {
        if (TryComp<MobSensesComponent>(uid, out var senses))
            senses.Resting = false;

        if (!_claims.TryGetValue(uid, out var claim))
            return;

        if (claim.Use.Pose != MobSpotPose.Stand && _buckle.IsBuckled(uid))
            _buckle.Unbuckle(uid, uid);

        if (TryComp<MobHauntComponent>(uid, out var haunt))
        {
            haunt.LastSpot = claim.Spot;
            haunt.LastSpotUntil = _timing.CurTime + claim.Use.Cooldown;
        }

        Release(uid);
    }

    private void Release(EntityUid uid)
    {
        if (!_claims.Remove(uid, out var claim) || !_users.TryGetValue(claim.Spot, out var users))
            return;

        users.RemoveAll(user => user.Mob == uid);
        if (users.Count == 0)
            _users.Remove(claim.Spot);
    }

    /// <summary>How many mobs hold a seat at the spot. Seats that ran out or whose mob is gone are dropped.</summary>
    private int Users(EntityUid spot, TimeSpan now)
    {
        if (!_users.TryGetValue(spot, out var users))
            return 0;

        for (var i = users.Count - 1; i >= 0; i--)
        {
            if (now < users[i].Until && Exists(users[i].Mob))
                continue;

            _claims.Remove(users[i].Mob);
            users.RemoveAt(i);
        }

        return users.Count;
    }

    /// <summary>The spots of one kind on the grid. An entry can be deleted or moved since.</summary>
    private List<EntityUid> GetSpots(EntityUid grid, MobSpotUse use)
    {
        if (use.Key == null)
        {
            var components = use.Whitelist.Components == null
                ? string.Empty
                : string.Join(',', use.Whitelist.Components);
            var tags = use.Whitelist.Tags == null ? string.Empty : string.Join(',', use.Whitelist.Tags);
            use.Key = $"{use.Pose}:{components}:{tags}";
        }

        if (_spots.TryGetValue((grid, use.Key), out var spots))
            return spots;

        if (_spots.Count >= ListCap)
            Sweep();

        spots = new List<EntityUid>();
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var uid))
        {
            if (!_whitelist.IsWhitelistPass(use.Whitelist, uid))
                continue;

            if (use.Pose != MobSpotPose.Stand
                && (!TryComp<StrapComponent>(uid, out var strap)
                    || strap.Position == StrapPosition.Down != (use.Pose == MobSpotPose.Lie)))
                continue;

            spots.Add(uid);
        }

        _spots[(grid, use.Key)] = spots;
        return spots;
    }

    /// <summary>Forgets grids that no longer exist.</summary>
    private void Sweep()
    {
        _gone.Clear();
        foreach (var key in _spots.Keys)
        {
            if (!Exists(key.Grid))
                _gone.Add(key);
        }

        foreach (var key in _gone)
        {
            _spots.Remove(key);
        }
    }
}
