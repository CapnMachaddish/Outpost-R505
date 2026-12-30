using System.Linq;
using System.Numerics;
using Content.Shared._WG.GhostEvents;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.GhostEvents.Sources;

/// <summary>
/// Fights on foot that players are being hurt in. Hits near each other are one fight. It counts who fights and says
/// where, and names nobody.
/// </summary>
public sealed partial class WGCloseCombatEventSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedCombatModeSystem _combatMode = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGBoardingEventSystem _boarding = default!;
    [Dependency] private WGLiveEventSystem _events = default!;
    [Dependency] private WGLivePeopleSystem _people = default!;

    /// <summary>Metres from a fight's last hit within which the next one is part of it.</summary>
    private const float Reach = 20f;

    /// <summary>Metres past which whoever did the hurting is not in the fight, such as a gunner on another ship.</summary>
    private const float ShotRange = 40f;

    private readonly List<Skirmish> _skirmishes = new();
    private readonly List<EntityUid> _gone = new();
    private int _nextId;
    private int _minHits;
    private TimeSpan _quiet;

    private sealed class Skirmish
    {
        public int Id;
        public string Key => $"combat:{Id}";
        public int Hits;
        public EntityUid Map;
        public Vector2 Centre;
        public EntityUid Target;
        public EntityUid? Place;
        public bool Listed;
        public readonly Dictionary<EntityUid, TimeSpan> Fighters = new();
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ActorComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGLiveEventSampleEvent>(OnSample, after: [typeof(WGBoardingEventSystem)]);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _skirmishes.Clear());
        Subs.CVar(_cfg, WGLiveEventCVars.CombatHits, value => _minHits = value, true);
        Subs.CVar(_cfg, WGLiveEventCVars.CombatSeconds, value => _quiet = TimeSpan.FromSeconds(value), true);
    }

    /// <summary>Whether a listed fight is at a place (<see cref="WGLivePerson.Place"/>), so the place needs no row of its own.</summary>
    public bool FightAt(EntityUid place)
    {
        foreach (var skirmish in _skirmishes)
        {
            if (skirmish.Listed && skirmish.Place == place)
                return true;
        }

        return false;
    }

    private void OnDamaged(Entity<ActorComponent> ent, ref DamageChangedEvent args)
    {
        if (!_events.Enabled || !args.DamageIncreased || args.Origin is not { } origin || origin == ent.Owner
            || !HasComp<MobStateComponent>(origin) || !HasComp<MobStateComponent>(ent) || HasComp<GhostComponent>(ent))
            return;

        // A surgeon hurts too, but not in combat mode.
        if (HasComp<ActorComponent>(origin) && !_combatMode.IsInCombatMode(origin))
            return;

        Hit(ent, origin);
    }

    private void Hit(EntityUid victim, EntityUid attacker)
    {
        var xform = Transform(victim);
        if (xform.MapUid is not { } map)
            return;

        var from = Transform(attacker);
        var position = _transform.GetWorldPosition(xform);
        if (from.MapUid != map || Vector2.Distance(position, _transform.GetWorldPosition(from)) > ShotRange)
            return;

        var skirmish = _skirmishes.Find(near => near.Map == map && Vector2.Distance(near.Centre, position) <= Reach);
        if (skirmish == null)
            _skirmishes.Add(skirmish = new Skirmish { Id = _nextId++, Map = map });

        var now = _timing.CurTime;
        skirmish.Hits++;
        skirmish.Centre = position;
        skirmish.Fighters[victim] = now;
        skirmish.Fighters[attacker] = now;
    }

    private void OnSample(ref WGLiveEventSampleEvent args)
    {
        for (var i = _skirmishes.Count - 1; i >= 0; i--)
        {
            var skirmish = _skirmishes[i];
            Prune(skirmish, args.Now);
            if (skirmish.Fighters.Count < 2)
            {
                _events.End(skirmish.Key);
                _skirmishes.RemoveAt(i);
                continue;
            }

            skirmish.Listed = skirmish.Hits >= _minHits && Report(skirmish, args.Lasts);
            if (!skirmish.Listed)
                _events.End(skirmish.Key);
        }
    }

    private void Prune(Skirmish skirmish, TimeSpan now)
    {
        _gone.Clear();
        foreach (var (fighter, last) in skirmish.Fighters)
        {
            if (now - last > _quiet || TerminatingOrDeleted(fighter))
                _gone.Add(fighter);
        }

        foreach (var fighter in _gone)
        {
            skirmish.Fighters.Remove(fighter);
        }
    }

    /// <summary>
    /// Lists a fight by the fighters a ghost would see. False when no player among them can be orbited, so the place
    /// keeps its own row.
    /// </summary>
    private bool Report(Skirmish skirmish, TimeSpan lasts)
    {
        var seen = skirmish.Fighters.Keys.Where(fighter => !_people.Hidden(fighter)).ToList();
        // Those aboard a ship or station for admins only are left out while the rest still make a fight.
        var open = seen.Where(fighter => !_people.AdminPlace(Transform(fighter).GridUid)).ToList();
        if (open.Count >= 2 && open.Any(fighter => HasComp<ActorComponent>(fighter)))
            seen = open;

        if (seen.Count < 2)
            return false;

        if (!seen.Contains(skirmish.Target) || !HasComp<ActorComponent>(skirmish.Target))
            skirmish.Target = seen.Where(fighter => HasComp<ActorComponent>(fighter)).OrderBy(fighter => fighter.Id).FirstOrDefault();

        if (!skirmish.Target.IsValid())
            return false;

        // Counted in, they make the fight one at their ship or station, and so for admins.
        var secret = seen.FirstOrDefault(fighter => _people.AdminPlace(Transform(fighter).GridUid));
        var xform = Transform(secret.IsValid() ? secret : skirmish.Target);
        skirmish.Place = _people.PlaceOf(xform);

        // The fight over a boarded ship is the boarding.
        if (skirmish.Place is { } ship && _boarding.IsBoarded(ship))
        {
            _events.End(skirmish.Key);
            return true;
        }

        var detail = skirmish.Place is { } place
            ? Loc.GetString("wg-live-event-combat-detail-place", ("count", seen.Count), ("place", _people.PlaceName(place)))
            : Loc.GetString("wg-live-event-combat-detail", ("count", seen.Count));
        var urgency = seen.Any(fighter => HasComp<ActorComponent>(fighter) && _mobState.IsCritical(fighter))
            ? WGLiveEventUrgency.Urgent
            : WGLiveEventUrgency.Notable;
        _people.Report(xform.GridUid, skirmish.Key, skirmish.Target, "wg-live-event-combat", detail, WGLiveEventKind.Fight, urgency, lasts,
            stakes: new WGLiveEventStakes(People: seen.Count, Downed: seen.Count(fighter => HasComp<ActorComponent>(fighter) && !_mobState.IsAlive(fighter))));
        return true;
    }
}
