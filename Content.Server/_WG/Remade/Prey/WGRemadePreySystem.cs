using System.Numerics;
using Content.Server._WG.Numob;
using Content.Server._WG.Remade.Abilities;
using Content.Server._WG.Remade.Conversion;
using Content.Server._WG.Remade.Holds;
using Content.Server.NPC.HTN;
using Content.Shared.Damage;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.NPC;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Remade.Prey;

/// <summary>
/// What the Remade do with someone who is down and still alive, as the numob job "RemadePrey". One of them takes hold
/// and drags the body off towards the largest group of its own within reach, holding off every fight until it is hurt
/// enough to let go; there, or where the body lies when there is nowhere to take it, the Remade feed on it, and with
/// enough of them round it they tear it apart (<see cref="WGRemadeHoldSystem"/>). Numob itself leaves the downed alone.
/// </summary>
public sealed partial class WGRemadePreySystem : EntitySystem, IMobJob
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private MobNavigationSystem _navigation = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGRemadeHoldSystem _holds = default!;

    /// <summary>A Monolith further off than this is no place to drag a body to.</summary>
    private const float SourceRange = 60f;

    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<WGRemadePreyStage>();

    private readonly HashSet<Entity<MobStateComponent>> _bodies = new();
    private readonly HashSet<Entity<WGRemadeFeederComponent>> _others = new();
    private readonly List<(EntityUid Uid, Vector2 At)> _candidates = new();
    private readonly HashSet<Entity<WGRemadeTakesPreyComponent>> _draggers = new();

    string IMobJob.JobName => "RemadePrey";
    int IMobJob.Priority => 85;
    MobJobCategory IMobJob.Category => MobJobCategory.Duty;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    string IMobJob.Stage(EntityUid mob) => Stage(mob).ToString();
    int IMobJob.Revision(EntityUid mob) => CompOrNull<WGRemadeTakesPreyComponent>(mob)?.Revision ?? 0;

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        goal = default;
        range = null;
        if (!TryComp<WGRemadeTakesPreyComponent>(mob, out var comp) || comp.Prey is not { } prey || TerminatingOrDeleted(prey))
            return false;

        if (!comp.Feeding && Tows(mob, prey))
        {
            if (comp.Den is not { } den || TerminatingOrDeleted(den))
                return false;

            range = comp.DropRange;
            goal = _navigation.Waypoint(mob, Transform(den).Coordinates, comp.DropRange);
            return true;
        }

        range = comp.GrabRange;
        goal = _navigation.Waypoint(mob, Transform(prey).Coordinates, comp.GrabRange);
        return true;
    }

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        if (!TryComp<WGRemadeTakesPreyComponent>(mob, out var comp) || comp.Prey is not { } prey)
            return HTNOperatorStatus.Finished;

        Entity<WGRemadeTakesPreyComponent> ent = (mob, comp);
        switch (stage)
        {
            case nameof(WGRemadePreyStage.Seek):
                if (!_interaction.InRangeUnobstructed(mob, prey, comp.GrabRange + 0.3f))
                    break;

                // Up again, or bagged, since it set off for them.
                if (!Down(prey) || _container.IsEntityOrParentInContainer(prey))
                {
                    Clear(ent, false);
                    break;
                }

                // Someone took hold of the body first, a friend pulling them clear: a pull here would take it from them.
                if (CompOrNull<PullableComponent>(prey)?.Puller is { } other && other != mob)
                {
                    Clear(ent, true);
                    break;
                }

                if (_pulling.TryStartPull(mob, prey))
                {
                    comp.Dragged++;
                    comp.DragUntil = _timing.CurTime + TimeSpan.FromSeconds(comp.DragTime);
                    _popup.PopupEntity(Loc.GetString("wg-remade-prey-drag", ("mob", mob), ("target", prey)), prey, PopupType.LargeCaution);
                    Turn(ent);
                }
                else
                {
                    // It can't be moved: it is eaten where it lies.
                    Settle(ent);
                }

                break;

            case nameof(WGRemadePreyStage.Drag):
                if (comp.Den is { } den
                    && !TerminatingOrDeleted(den)
                    && Tows(mob, prey)
                    && !_transform.InRange(Transform(mob).Coordinates, Transform(den).Coordinates, comp.DropRange + 0.6f))
                {
                    break;
                }

                Settle(ent);
                break;

            case nameof(WGRemadePreyStage.Feed):
                return Feed(ent, prey);
        }

        return HTNOperatorStatus.Finished;
    }

    bool IMobJob.CanActInPlace(EntityUid mob, string stage) => false;

    void IMobJob.GoalUnreachable(EntityUid mob, MobJobFailure failure)
    {
        if (TryComp<WGRemadeTakesPreyComponent>(mob, out var comp))
            Clear((mob, comp), true);
    }

    void IMobJob.GoalEnded(EntityUid mob, MobJobEnd end)
    {
        // A walk that fails at once would be planned again every tick: the body is left a while.
        if (end == MobJobEnd.Failed && TryComp<WGRemadeTakesPreyComponent>(mob, out var comp))
            Clear((mob, comp), true);
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRemadeTakesPreyComponent, MobSenseHostilesEvent>(OnSenseHostiles);
        SubscribeLocalEvent<WGRemadeTakesPreyComponent, PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<WGRemadeTakesPreyComponent, MobTraitsRemovedEvent>(OnTraitsRemoved);
        SubscribeLocalEvent<WGRemadeTakesPreyComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    /// <summary>Where its business with the body stands, read off the body as it is now.</summary>
    public WGRemadePreyStage Stage(EntityUid mob)
    {
        if (!TryComp<WGRemadeTakesPreyComponent>(mob, out var comp) || comp.Prey is not { } prey || TerminatingOrDeleted(prey))
            return WGRemadePreyStage.None;

        if (comp.Feeding)
            return WGRemadePreyStage.Feed;

        return Tows(mob, prey) ? WGRemadePreyStage.Drag : WGRemadePreyStage.Seek;
    }

    /// <summary>One making off with a body fights nobody: every hostile is only watched, until it is hurt enough to let go.</summary>
    private void OnSenseHostiles(Entity<WGRemadeTakesPreyComponent> ent, ref MobSenseHostilesEvent args)
    {
        if (ent.Comp.Prey == null || ent.Comp.Feeding)
            return;

        foreach (var hostile in args.Hostiles)
        {
            args.Held.Add(hostile);
        }

        args.Hostiles.Clear();
    }

    private void OnPlayerAttached(Entity<WGRemadeTakesPreyComponent> ent, ref PlayerAttachedEvent args)
    {
        Clear(ent, false);
    }

    private void OnTraitsRemoved(Entity<WGRemadeTakesPreyComponent> ent, ref MobTraitsRemovedEvent args)
    {
        Clear(ent, false);
    }

    private void OnMobStateChanged(Entity<WGRemadeTakesPreyComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            Clear(ent, false);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGRemadeTakesPreyComponent, ActiveNPCComponent, NumobComponent>();
        while (query.MoveNext(out var uid, out var comp, out _, out var ai))
        {
            if (!ai.Live || now < comp.NextCheck)
                continue;

            comp.NextCheck = now + _ai.Pace(uid, comp.CheckInterval);
            Entity<WGRemadeTakesPreyComponent> ent = (uid, comp);
            if (comp.Prey is { } prey)
                Keep(ent, prey, now);
            else
                Look(ent);
        }
    }

    /// <summary>Drops a body it can no longer have, lets go when hurt or out of time, and finds the others again if they moved off.</summary>
    private void Keep(Entity<WGRemadeTakesPreyComponent> ent, EntityUid prey, TimeSpan now)
    {
        var comp = ent.Comp;
        if (!Down(prey) || _container.IsEntityOrParentInContainer(prey))
        {
            Clear(ent, false);
            return;
        }

        if (comp.Feeding)
            return;

        // Someone else has hold of the body.
        if (CompOrNull<PullableComponent>(prey)?.Puller is { } puller && puller != ent.Owner)
        {
            Clear(ent, true);
            return;
        }

        if (Taken(ent) - comp.DamageAtClaim >= comp.LetGoDamage)
        {
            _popup.PopupEntity(Loc.GetString("wg-remade-prey-drop", ("mob", ent.Owner), ("target", prey)), prey, PopupType.Medium);
            Clear(ent, true);
            return;
        }

        if (!Tows(ent, prey))
            return;

        if (now >= comp.DragUntil)
        {
            Settle(ent);
            return;
        }

        if (comp.Den is { } den && !TerminatingOrDeleted(den) && !_mobState.IsDead(den))
            return;

        if (FindDen(ent, prey) is { } next)
        {
            comp.Den = next;
            Turn(ent);
        }
        else
        {
            Settle(ent);
        }
    }

    /// <summary>Takes on the nearest downed body: to drag off if it can and there is somewhere to take it, otherwise to eat.</summary>
    private void Look(Entity<WGRemadeTakesPreyComponent> ent)
    {
        if (!_mobState.IsAlive(ent))
            return;

        var comp = ent.Comp;
        var here = _transform.GetMapCoordinates(ent);
        _bodies.Clear();
        _lookup.GetEntitiesInRange(here, comp.SearchRange, _bodies);
        EntityUid? best = null;
        var bestDistance = float.MaxValue;
        foreach (var body in _bodies)
        {
            if (body.Owner == ent.Owner
                || IsRemade(body)
                || !Down(body)
                || _container.IsEntityOrParentInContainer(body)
                || _errands.RejectedFor(ent, body, LeftKind))
            {
                continue;
            }

            var distance = Vector2.Distance(_transform.GetMapCoordinates(body).Position, here.Position);
            if (distance >= bestDistance || comp.MaxFeeders > 0 && Assigned(ent, body, out _) >= comp.MaxFeeders)
                continue;

            best = body;
            bestDistance = distance;
        }

        if (best is not { } prey)
            return;

        var others = Assigned(ent, prey, out var dragged);
        var draggable = _holds.MayDrag(prey)
            && !_holds.IsPinned(prey)
            && CompOrNull<PullableComponent>(prey)?.Puller == null;
        EntityUid? den = null;
        if (comp.Drags
            && draggable
            && !dragged
            && _pulling.CanPull(ent, prey)
            && !NearerDragger(ent, prey, bestDistance)
            && FindDen(ent, prey) is { } found
            && _errands.TryClaim(ent, prey, MobClaimPurpose.Host))
        {
            den = found;
        }

        // Only the last place is left, and a nearer one free to drag the body has yet to look: it is kept for that one.
        if (den == null
            && comp.MaxFeeders > 0
            && others >= comp.MaxFeeders - 1
            && draggable
            && !dragged
            && NearerDragger(ent, prey, bestDistance, freeOnly: true))
        {
            return;
        }

        comp.Prey = prey;
        comp.Den = den;
        comp.Feeding = den == null;
        comp.DamageAtClaim = Taken(ent);
        Turn(ent);
    }

    /// <summary>
    /// How many of the others have business with this body, wherever they are now, and whether one of them is dragging
    /// it or on its way to.
    /// </summary>
    private int Assigned(EntityUid mob, EntityUid body, out bool dragged)
    {
        var count = 0;
        dragged = false;
        var query = EntityQueryEnumerator<WGRemadeTakesPreyComponent>();
        while (query.MoveNext(out var uid, out var other))
        {
            if (uid == mob || other.Prey != body || !_mobState.IsAlive(uid))
                continue;

            count++;
            dragged |= !other.Feeding;
        }

        return count;
    }

    /// <summary>
    /// Whether another Remade free to drag stands nearer the body. It gets the body, at its own next look; this one comes
    /// to feed instead. With <paramref name="freeOnly"/>, one that has business with any body already doesn't count.
    /// </summary>
    private bool NearerDragger(Entity<WGRemadeTakesPreyComponent> ent, EntityUid prey, float distance, bool freeOnly = false)
    {
        // It stands right on the body: nobody is nearer, and a lookup needs a range above zero.
        if (distance <= 0f)
            return false;

        var at = _transform.GetMapCoordinates(prey);
        _draggers.Clear();
        _lookup.GetEntitiesInRange(at, distance, _draggers);
        foreach (var other in _draggers)
        {
            if (other.Owner == ent.Owner
                || !other.Comp.Drags
                || other.Comp.Prey != null && (freeOnly || other.Comp.Prey != prey)
                || !_mobState.IsAlive(other)
                || !HasComp<ActiveNPCComponent>(other)
                || !_pulling.CanPull(other, prey)
                || _errands.RejectedFor(other, prey, LeftKind)
                || Vector2.Distance(_transform.GetMapCoordinates(other).Position, at.Position) >= distance)
            {
                continue;
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// One of the others to drag a body towards: of the living Remade far enough from the body, the one with the most of
    /// its own about it, and of those the nearest. With none, its Monolith if it has one near enough.
    /// </summary>
    private EntityUid? FindDen(Entity<WGRemadeTakesPreyComponent> ent, EntityUid prey)
    {
        var comp = ent.Comp;
        var at = _transform.GetMapCoordinates(prey);
        _others.Clear();
        _candidates.Clear();
        _lookup.GetEntitiesInRange(at, comp.DenRange, _others);
        foreach (var other in _others)
        {
            if (other.Owner != ent.Owner && !_mobState.IsDead(other))
                _candidates.Add((other.Owner, _transform.GetMapCoordinates(other).Position));
        }

        EntityUid? best = null;
        var bestCount = 0;
        var bestDistance = float.MaxValue;
        foreach (var (uid, position) in _candidates)
        {
            var distance = Vector2.Distance(position, at.Position);
            if (distance < comp.DenGap)
                continue;

            var count = 0;
            foreach (var (_, near) in _candidates)
            {
                if (Vector2.Distance(near, position) <= comp.DenCluster)
                    count++;
            }

            if (count < bestCount || count == bestCount && distance >= bestDistance)
                continue;

            best = uid;
            bestCount = count;
            bestDistance = distance;
        }

        if (best != null)
            return best;

        if (CompOrNull<WGRemadeComponent>(ent)?.Source is { } source && !TerminatingOrDeleted(source))
        {
            var there = _transform.GetMapCoordinates(source);
            var gap = Vector2.Distance(there.Position, at.Position);
            if (there.MapId == at.MapId && gap >= comp.DenGap && gap <= SourceRange)
                return source;
        }

        return null;
    }

    /// <summary>A bite out of the body it stands over. It stays at it while the body lives and lies there.</summary>
    private HTNOperatorStatus Feed(Entity<WGRemadeTakesPreyComponent> ent, EntityUid prey)
    {
        var comp = ent.Comp;
        if (!Down(prey) || !_interaction.InRangeUnobstructed(ent.Owner, prey, comp.GrabRange + 0.6f))
            return HTNOperatorStatus.Finished;

        var now = _timing.CurTime;
        if (now < comp.NextFeed)
            return HTNOperatorStatus.Continuing;

        comp.NextFeed = now + TimeSpan.FromSeconds(comp.FeedInterval);
        comp.Feeds++;
        _holds.MarkHelpless(prey, ent);
        _holds.Feed(ent, prey, comp.FeedDamage, comp.FeedBleed, comp.FeedSound, "wg-remade-prey-feed");
        return HTNOperatorStatus.Continuing;
    }

    /// <summary>Lets go of the body where it is and stays to eat: it has brought it to the others, or as far as it will get.</summary>
    private void Settle(Entity<WGRemadeTakesPreyComponent> ent)
    {
        if (ent.Comp.Prey is not { } prey || !LetGo(ent, prey))
            return;

        _holds.MarkDelivered(prey, ent.Comp.LeaveTime);
        ent.Comp.Den = null;
        ent.Comp.Feeding = true;
        Turn(ent);
    }

    /// <summary>Whether a body is down and still alive, which is when the Remade have this business with it.</summary>
    private bool Down(EntityUid body)
    {
        return !TerminatingOrDeleted(body) && !_mobState.IsDead(body) && _ai.IsDowned(body);
    }

    private bool IsRemade(EntityUid uid)
    {
        return HasComp<WGRemadeComponent>(uid) || HasComp<WGRemadeFeederComponent>(uid) || HasComp<WGRemadeAbilitiesComponent>(uid);
    }

    private bool Tows(EntityUid mob, EntityUid prey)
    {
        return CompOrNull<PullableComponent>(prey)?.Puller == mob;
    }

    private float Taken(EntityUid uid)
    {
        return TryComp<DamageableComponent>(uid, out var damageable) ? damageable.TotalDamage.Float() : 0f;
    }

    /// <summary>
    /// Lets go of the body if it is the one holding it, and gives up its claim. Returns whether the body is free of it.
    /// The release asks nothing of the Remade itself, so one that is dead or stunned still lets go.
    /// </summary>
    private bool LetGo(EntityUid mob, EntityUid prey)
    {
        if (TryComp<PullableComponent>(prey, out var pullable)
            && pullable.Puller == mob
            && !_pulling.TryStopPull(prey, pullable))
        {
            return false;
        }

        _errands.Release(mob, prey);
        return true;
    }

    /// <summary>A new body or a new purpose: the plan made for the old one is dropped.</summary>
    private void Turn(Entity<WGRemadeTakesPreyComponent> ent)
    {
        ent.Comp.Revision++;
        _jobs.Invalidate(ent);
    }

    /// <summary>The reject list of bodies a Remade gave up on.</summary>
    private const string LeftKind = "WGRemadePreyLeft";

    /// <summary>Lets go of the body and drops the business, and with <paramref name="leave"/> passes it over a while.</summary>
    private void Clear(Entity<WGRemadeTakesPreyComponent> ent, bool leave)
    {
        if (ent.Comp.Prey is not { } prey)
            return;

        var towing = Tows(ent, prey);
        // Still in its grip: it tries again at its next look, rather than forgetting a body it is dragging.
        if (!LetGo(ent, prey))
            return;

        if (leave)
        {
            _errands.Reject(ent, prey, TimeSpan.FromSeconds(ent.Comp.LeaveTime), LeftKind);
            if (towing && !TerminatingOrDeleted(prey))
                _holds.MarkDelivered(prey, ent.Comp.LeaveTime);
        }

        ent.Comp.Prey = null;
        ent.Comp.Den = null;
        ent.Comp.Feeding = false;
        Turn(ent);
    }
}
