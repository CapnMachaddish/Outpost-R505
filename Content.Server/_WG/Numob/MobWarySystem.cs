using Content.Shared.Damage;
using Content.Shared.Interaction.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.NPC;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Moves a wary mob between calm, uneasy, hold, flee and fight. Its senses notice what it fears and keep the threat it
/// watches; its flight is its morale's flee state, which follows <see cref="IsFleeing"/>.
/// </summary>
public sealed partial class MobWarySystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private MobAggroSystem _aggro = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobBarkSystem _bark = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>The <see cref="MobAggroSystem"/> owner of the aggro a wary mob takes to fight its threat.</summary>
    public const string WaryAggro = "numob-wary";

    private static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>How far from a shot warning mobs are looked for. Each one's own notice range still applies.</summary>
    private const float ShotLookup = 30f;

    private readonly HashSet<Entity<NpcFactionMemberComponent>> _nearby = new();
    private readonly HashSet<ProtoId<NpcFactionPrototype>> _fears = new();
    private readonly List<EntityUid> _targets = new();
    private readonly HashSet<Entity<MobWaryComponent>> _allies = new();
    private readonly HashSet<Entity<MobWaryComponent>> _shotHeard = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobWaryComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<MobWaryComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<MobWaryComponent, MobSenseHostilesEvent>(OnSenseHostiles);
        SubscribeLocalEvent<MobWaryComponent, MobTraitsRemovedEvent>(OnTraitsRemoved);
        SubscribeLocalEvent<MobWaryComponent, MobStandDownEvent>(OnStandDown);

        // Steps on what the sense pass just saw.
        UpdatesAfter.Add(typeof(MobSensesSystem));
    }

    /// <summary>Steps each awake wary mob's state on its sense interval, so preconditions only read it.</summary>
    public override void Update(float frameTime)
    {
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MobWaryComponent, ActiveNPCComponent, NumobComponent>();
        while (query.MoveNext(out var uid, out var wary, out _, out var ai))
        {
            if (!ai.Live || now < wary.NextCheck)
                continue;

            var senses = _senses.Sense(uid);
            wary.NextCheck = now + _ai.Pace(uid, senses?.SenseInterval ?? DefaultInterval);
            Evaluate((uid, wary), senses, now);
        }
    }

    private void OnShutdown(Entity<MobWaryComponent> ent, ref ComponentShutdown args)
    {
        _aggro.ReleaseAll(ent.Owner, WaryAggro);
    }

    private void OnDamageChanged(Entity<MobWaryComponent> ent, ref DamageChangedEvent args)
    {
        if (!_ai.Running || !args.DamageIncreased || !_ai.TryAttacker(ent.Owner, args.Origin, out var origin)
            || !_mobState.IsAlive(ent)
            || _ai.IsAlly(ent.Owner, origin))
            return;

        ent.Comp.ProvokedUntil = _timing.CurTime + ent.Comp.HoldTime;
        Startle(ent, origin, _transform.GetMapCoordinates(origin), true, true);
    }

    /// <summary>
    /// Has the senses track what the mob fears and the threat it watches, held so they are never picked to fight, and
    /// holds every other known entity its faction is not hostile to: a wary mob fights only what it has claimed.
    /// </summary>
    private void OnSenseHostiles(Entity<MobWaryComponent> ent, ref MobSenseHostilesEvent args)
    {
        foreach (var entry in args.Known)
        {
            if (!args.Hostiles.Contains(entry.Uid))
                args.Held.Add(entry.Uid);
        }

        if (ent.Comp.Fears.Count > 0)
        {
            _nearby.Clear();
            _fears.Clear();
            _fears.UnionWith(ent.Comp.Fears);
            _faction.WgGetNearbyMembers(ent, ent.Comp.NoticeRange, _nearby, _fears);
            foreach (var other in _nearby)
            {
                // The index cells can be a refile behind: the member's own factions decide.
                if (other.Owner != ent.Owner && _faction.IsMemberOfAny(other.AsNullable(), ent.Comp.Fears))
                    Watch(other.Owner, args);
            }
        }

        if (_senses.Sense(ent) is { Threat: { } threat } senses
            && _timing.CurTime < senses.ThreatUntil
            && !TerminatingOrDeleted(threat))
            Watch(threat, args);
    }

    /// <summary>Adds the entity to the sense pass's candidates as held, unless its faction already makes it hostile.</summary>
    private static void Watch(EntityUid uid, MobSenseHostilesEvent args)
    {
        if (args.Hostiles.Contains(uid))
            return;

        args.Hostiles.Add(uid);
        args.Held.Add(uid);
    }

    /// <summary>The mob's wary state, as its last step left it. Reading it changes nothing.</summary>
    public MobWaryState GetState(EntityUid uid)
    {
        return CompOrNull<MobWaryComponent>(uid)?.State ?? MobWaryState.Calm;
    }

    /// <summary>
    /// The wary state the mob's tree acts on: an attack command outranks watching and backing off, so it reads calm then,
    /// and a fight stays a fight. Changes nothing.
    /// </summary>
    public MobWaryState GetActingState(EntityUid uid)
    {
        var state = GetState(uid);
        return state is MobWaryState.Uneasy or MobWaryState.Hold && _commands.Kind(uid) == MobCommandKind.Attack
            ? MobWaryState.Calm
            : state;
    }

    /// <summary>Whether the wary mob is running from its threat: its morale flees while this holds.</summary>
    public bool IsFleeing(EntityUid uid)
    {
        return GetState(uid) == MobWaryState.Flee;
    }

    /// <summary>
    /// Whether the mob only warns this hostile for now: it warns, is not fighting and fears its faction.
    /// </summary>
    public bool HoldsOff(MobWaryComponent wary, EntityUid hostile)
    {
        return wary.Warns
            && wary.State != MobWaryState.Fight
            && _faction.IsMemberOfAny(hostile, wary.Fears);
    }

    /// <summary>
    /// Ends the warning of every warning mob that fears the shooter and sees it fire inside its notice range.
    /// </summary>
    public void HeardShot(EntityUid shooter)
    {
        if (!HasComp<NpcFactionMemberComponent>(shooter))
            return;

        var now = _timing.CurTime;
        var position = _transform.GetMapCoordinates(shooter);
        _shotHeard.Clear();
        _lookup.GetEntitiesInRange(position, ShotLookup, _shotHeard);
        foreach (var mob in _shotHeard)
        {
            var wary = mob.Comp;
            if (!wary.Warns
                || !wary.ShotsProvoke
                || wary.State == MobWaryState.Fight
                || mob.Owner == shooter
                || !_mobState.IsAlive(mob)
                || !_faction.IsMemberOfAny(shooter, wary.Fears))
                continue;

            var own = _transform.GetMapCoordinates(mob);
            if (own.MapId != position.MapId
                || (own.Position - position.Position).Length() > wary.NoticeRange
                || !_senses.CanSee(own, position))
                continue;

            wary.ProvokedUntil = now + wary.HoldTime;
            Startle(mob, shooter, position, true, true);
        }
    }

    /// <summary>Gets where the threat was last seen, unless the mob is calm.</summary>
    public bool TryGetThreat(EntityUid uid, out MapCoordinates position)
    {
        position = MapCoordinates.Nullspace;
        return GetState(uid) != MobWaryState.Calm && _senses.TryGetThreatPosition(uid, out position);
    }

    /// <summary>Makes the entity, or the position alone, the mob's threat and either reacts or makes a calm mob uneasy.</summary>
    public void Startle(Entity<MobWaryComponent> ent, EntityUid? threat, MapCoordinates position, bool react, bool spread)
    {
        var now = _timing.CurTime;
        // A bare position never displaces a threat the mob still tracks.
        if (TryComp<MobSensesComponent>(ent, out var senses) && (threat != null || now >= senses.ThreatUntil))
            _senses.SetThreat((ent, senses), threat, position, now + ent.Comp.HoldTime);

        if (react)
            React(ent, now, spread);
        else if (ent.Comp.State == MobWaryState.Calm)
            Set(ent, MobWaryState.Uneasy, now, spread);
    }

    /// <summary>Corners a fleeing mob with no way out, so it fights a close threat in melee or holds.</summary>
    public void NoRetreat(EntityUid uid)
    {
        if (!TryComp<MobWaryComponent>(uid, out var wary) || wary.State != MobWaryState.Flee)
            return;

        var now = _timing.CurTime;
        wary.CorneredUntil = now + wary.FightTime;
        var own = _transform.GetMapCoordinates(uid);
        var fight = CurrentThreat(uid, now) is { } threat
            && HasComp<MeleeWeaponComponent>(uid)
            && (_transform.GetMapCoordinates(threat).Position - own.Position).Length() <= wary.PanicRange
            && (!wary.FightsOnlyAttacker
                || TryComp<MobSensesComponent>(uid, out var senses)
                && senses.Threat == threat
                && now < senses.ThreatUntil);

        Set((uid, wary), fight ? MobWaryState.Fight : MobWaryState.Hold, now, false);
    }

    /// <summary>
    /// What the mob's react range is multiplied by: less with allies near, more for a threat in the dark and
    /// more the farther the mob is from home.
    /// </summary>
    private float ReactScale(Entity<MobWaryComponent> ent, MobSensesComponent? senses, EntityUid threat,
        MapCoordinates own, TimeSpan now)
    {
        var wary = ent.Comp;
        var scale = 1f;
        if (wary.GroupScale < 1f)
        {
            _allies.Clear();
            _lookup.GetEntitiesInRange(own, wary.NoticeRange, _allies);
            foreach (var ally in _allies)
            {
                if (ally.Owner == ent.Owner || !_mobState.IsAlive(ally)
                    || !_faction.IsEntityFriendly(ent.Owner, ally.Owner))
                    continue;

                scale *= wary.GroupScale;
                if (scale <= wary.GroupFloor)
                    break;
            }

            scale = MathF.Max(scale, wary.GroupFloor);
        }

        if (wary.DarkScale > 1f && senses != null && !_senses.IsLit(senses, threat, now))
            scale *= wary.DarkScale;

        if (wary.HomeScale > 0f
            && TryComp<MobLeashComponent>(ent, out var leash)
            && leash.Home.IsValid(EntityManager))
        {
            var home = _transform.ToMapCoordinates(leash.Home);
            if (home.MapId == own.MapId)
                scale *= 1f + MathF.Min(wary.HomeMax, wary.HomeScale * (home.Position - own.Position).Length());
        }

        return scale;
    }

    /// <summary>Finds the nearest visible threat or feared mob and steps the wary state.</summary>
    private void Evaluate(Entity<MobWaryComponent> ent, MobSensesComponent? senses, TimeSpan now)
    {
        var uid = ent.Owner;
        var wary = ent.Comp;
        var seen = Nearest(senses, wary.NoticeRange);
        var seenPosition = seen != null ? _ai.ToMap(seen.Position) : MapCoordinates.Nullspace;
        var seenDistance = seen?.Distance ?? float.MaxValue;
        var react = wary.ReactRange * (_senses.IsRushed(uid) ? wary.RushScale : 1f);

        if (seen != null && senses != null)
        {
            react *= ReactScale(ent, senses, seen.Uid, _transform.GetMapCoordinates(uid), now);
            _senses.SetThreat((uid, senses), seen.Uid, seenPosition, now + wary.HoldTime);
        }
        else if (wary.State == MobWaryState.Calm
                 && wary.Reaction == MobWaryReaction.Flee
                 && _senses.TryGetAlert(uid, out var alert, out _))
        {
            _senses.ClearAlert(uid);
            Startle(ent, null, alert, false, false);
            return;
        }

        switch (wary.State)
        {
            case MobWaryState.Calm:
            case MobWaryState.Uneasy:
                if (seen == null)
                {
                    if (wary.State == MobWaryState.Uneasy
                        && now - LastSeen(uid, wary, senses) > (senses?.LostGap ?? DefaultInterval))
                        Set(ent, MobWaryState.Calm, now, false);

                    break;
                }

                var pressed = seenDistance <= react
                    || wary.Reaction == MobWaryReaction.Fight
                    && wary.State == MobWaryState.Uneasy
                    && now - wary.StateSince >= wary.Patience;

                var warning = wary.Reaction == MobWaryReaction.Fight && wary.WarningTime > TimeSpan.Zero
                    && (wary.State == MobWaryState.Calm || now - wary.StateSince < wary.WarningTime);
                if (pressed && !warning && CanReact(ent, seen.Uid, seenPosition, now))
                    React(ent, now, true);
                else if (wary.State == MobWaryState.Calm)
                {
                    Set(ent, MobWaryState.Uneasy, now, true);
                }
                else if (wary.Warns && now >= wary.NextWarn)
                {
                    wary.NextWarn = now + wary.WarnInterval;
                    _bark.TryBark(uid, MobBarkKind.Warn, target: seen.Uid);
                }

                break;
            case MobWaryState.Hold:
                if (seen != null && seenDistance <= react && CanReact(ent, seen.Uid, seenPosition, now))
                    React(ent, now, true);
                else if (now - wary.StateSince >= wary.HoldTime)
                    Set(ent, seen != null ? MobWaryState.Uneasy : MobWaryState.Calm, now, false);

                break;
            case MobWaryState.Flee:
                var away = seen != null ? seenDistance : ThreatDistance(uid);
                if (away >= wary.RunDistance || seen == null && now - LastSeen(uid, wary, senses) > wary.HoldTime)
                    Set(ent, MobWaryState.Hold, now, false);

                break;
            case MobWaryState.Fight:
                if (FightTarget(uid) is not { } target || !_mobState.IsAlive(target))
                {
                    Set(ent, MobWaryState.Hold, now, false);
                    break;
                }

                if (wary.Reaction == MobWaryReaction.Flee)
                {
                    if (now - wary.StateSince >= wary.FightTime)
                        Set(ent, MobWaryState.Flee, now, false);

                    break;
                }

                var last = _senses.GetKnown(uid, target)?.LastSeen ?? TimeSpan.Zero;
                if (now - (last > wary.StateSince ? last : wary.StateSince) > wary.HoldTime
                    || !TryComp(target, out TransformComponent? targetXform)
                    || !CanReact(ent, target, _transform.GetMapCoordinates(target, targetXform), now))
                    Set(ent, MobWaryState.Hold, now, false);

                break;
        }
    }

    /// <summary>The nearest known entity the last sense pass saw within the range, held ones included.</summary>
    private MobKnownHostile? Nearest(MobSensesComponent? senses, float range)
    {
        if (senses == null)
            return null;

        MobKnownHostile? nearest = null;
        foreach (var entry in senses.Known)
        {
            // A contact can disappear between the sense pass and this check.
            if (entry.Visible && entry.Distance <= range && (nearest == null || entry.Distance < nearest.Distance)
                && !TerminatingOrDeleted(entry.Uid))
                nearest = entry;
        }

        return nearest;
    }

    /// <summary>When the mob last saw its threat, or entered its state if later.</summary>
    private TimeSpan LastSeen(EntityUid uid, MobWaryComponent wary, MobSensesComponent? senses)
    {
        var last = wary.StateSince;
        if (senses?.Threat is { } threat && _senses.GetKnown(uid, threat) is { } known && known.LastSeen > last)
            last = known.LastSeen;

        return last;
    }

    /// <summary>The threat the mob's senses keep, while they keep it.</summary>
    private EntityUid? CurrentThreat(EntityUid uid, TimeSpan now)
    {
        return _senses.Sense(uid) is { Threat: { } threat } senses && now < senses.ThreatUntil && Exists(threat)
            ? threat
            : null;
    }

    /// <summary>How far the mob is from where its threat was last seen.</summary>
    private float ThreatDistance(EntityUid uid)
    {
        var own = _transform.GetMapCoordinates(uid);
        return _senses.TryGetThreatPosition(uid, out var at) && at.MapId == own.MapId
            ? (at.Position - own.Position).Length()
            : float.MaxValue;
    }

    /// <summary>The target the mob claimed aggro on to fight.</summary>
    private EntityUid? FightTarget(EntityUid uid)
    {
        _targets.Clear();
        _aggro.GetTargets(uid, WaryAggro, _targets);
        return _targets.Count > 0 ? _targets[0] : null;
    }

    private void OnTraitsRemoved(Entity<MobWaryComponent> ent, ref MobTraitsRemovedEvent args)
    {
        Reset(ent);
    }

    private void OnStandDown(Entity<MobWaryComponent> ent, ref MobStandDownEvent args)
    {
        Reset(ent);
    }

    /// <summary>Returns the mob to calm and drops the aggro it took.</summary>
    public void Reset(EntityUid uid)
    {
        if (!TryComp<MobWaryComponent>(uid, out var wary))
            return;

        _aggro.ReleaseAll(uid, WaryAggro);
        wary.State = MobWaryState.Calm;
        wary.StateSince = _timing.CurTime;
    }

    /// <summary>Whether the mob may react: fleeing, provoked off a hard leash, or the threat in its leash.</summary>
    private bool CanReact(Entity<MobWaryComponent> ent, EntityUid threat, MapCoordinates position, TimeSpan now)
    {
        return ent.Comp.Reaction == MobWaryReaction.Flee
            || now < ent.Comp.ProvokedUntil && !(TryComp<MobLeashComponent>(ent, out var leash) && leash.Hard)
            || TryComp(threat, out TransformComponent? xform) && _ai.IsInsideLeash(ent, xform.GridUid, position);
    }

    /// <summary>Fights if its reaction is Fight, else flees, or holds if cornered, unless already fighting.</summary>
    private void React(Entity<MobWaryComponent> ent, TimeSpan now, bool spread)
    {
        if (ent.Comp.Reaction == MobWaryReaction.Fight)
        {
            Set(ent, MobWaryState.Fight, now, spread);
            return;
        }

        if (ent.Comp.State == MobWaryState.Fight)
            return;

        Set(ent, now < ent.Comp.CorneredUntil ? MobWaryState.Hold : MobWaryState.Flee, now, spread);
    }

    /// <summary>Changes the wary state, swaps aggro and warns allies through the senses when asked.</summary>
    private void Set(Entity<MobWaryComponent> ent, MobWaryState state, TimeSpan now, bool spread)
    {
        var wary = ent.Comp;
        if (wary.State == state)
            return;

        // Without the claim the target is no hostile of its faction, so the senses hold it and the fight ends.
        if (wary.State == MobWaryState.Fight)
            _aggro.ReleaseAll(ent.Owner, WaryAggro);

        wary.State = state;
        wary.StateSince = now;
        _ai.Log(ent, MobDecisionKind.Wary, _senses.TryGetThreatPosition(ent, out var at) ? at : null, (float) state);

        switch (state)
        {
            case MobWaryState.Calm:
                _senses.ClearThreat(ent);
                if (wary.Reaction == MobWaryReaction.Flee)
                    _senses.ClearAlert(ent);

                return;
            case MobWaryState.Hold:
                return;
            case MobWaryState.Uneasy:
                if (spread && wary.WarningTime > TimeSpan.Zero && wary.Reaction == MobWaryReaction.Fight)
                    _popup.PopupEntity(Loc.GetString("numob-territorial-warning", ("mob", ent.Owner)), ent, PopupType.MediumCaution);

                if (spread && (wary.NoticeSound ?? CompOrNull<InteractionPopupComponent>(ent)?.InteractSuccessSound) is { } sound)
                    _audio.PlayPvs(sound, ent);

                break;
            case MobWaryState.Fight:
                if (CurrentThreat(ent, now) is { } threat)
                    _aggro.Claim(ent.Owner, threat, WaryAggro);

                break;
        }

        if (spread)
            _senses.WarnAllies(ent, state != MobWaryState.Uneasy);
    }
}
