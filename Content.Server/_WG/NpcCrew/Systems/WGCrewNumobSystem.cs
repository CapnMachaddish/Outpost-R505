using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Cuffs.Components;
using Content.Shared.NPC.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Crew are numob mobs (the Crew mob family) that keep their own rules of engagement. Numob's senses notice, see,
/// track, share and report the hostiles; <see cref="WGCrewWeaponSystem.Assess"/> only judges them, once a pass through
/// numob's <see cref="MobJudgeHostileEvent"/>, into those a crewman may engage, those it keeps track of but only covers
/// (numob's held hostiles) and those it leaves be. The crew's marked hostiles add to the pass. Its skill is a numob trait (<see cref="WGCrewSkills.Profile.Trait"/>) and its kit sets numob's values as
/// the traits go on; a spawner that changes either calls <see cref="NumobSystem.ReapplyTraits"/>.
/// What its crewmates saw reaches it through numob's squad memory and radio reports; anything else that names a
/// hostile tells its senses through <see cref="MobSensesSystem.Report"/>. A crewman's allies are those its own weapons
/// spare (<see cref="WGCrewFriendlyFireSystem.IsCrewAlly"/>). Its numob group (<see cref="MobGroupKey"/>) is its crew
/// on its post's grid. Their tree stays <c>WGCrewCompound</c>, which fights through numob's combat subtree and takes
/// commands.
/// </summary>
public sealed partial class WGCrewNumobSystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private WGCrewFriendlyFireSystem _friendlyFire = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGCrewTaskBoardSystem _board = default!;
    [Dependency] private WGCrewWeaponSystem _weapons = default!;
    [Dependency] private WGPilotDutySystem _pilots = default!;
    [Dependency] private WGGunnerDutySystem _gunners = default!;
    [Dependency] private WGCrewWorkSystem _work = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private EntityQuery<WGCrewComponent> _crewQuery;

    /// <summary>Scratch for one handler call: every hostile the pass offered so far.</summary>
    private readonly HashSet<EntityUid> _seen = new();

    public override void Initialize()
    {
        base.Initialize();
        _crewQuery = GetEntityQuery<WGCrewComponent>();
        SubscribeLocalEvent<WGCrewComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGCrewComponent, CuffedStateChangeEvent>(OnCuffChange);
        SubscribeLocalEvent<WGCrewComponent, MobSenseHostilesEvent>(OnSenseHostiles);
        SubscribeLocalEvent<WGCrewComponent, MobAllyCheckEvent>(OnAllyCheck);
        SubscribeLocalEvent<WGCrewComponent, MobShotPassesAllyEvent>(OnShotPassesAlly);
        SubscribeLocalEvent<WGCrewComponent, MobGroupKeyEvent>(OnGroupKey);
        SubscribeLocalEvent<WGCrewComponent, MobCollectTraitsEvent>(OnCollectTraits);
        SubscribeLocalEvent<WGCrewComponent, MobTraitsAppliedEvent>(OnTraitsApplied);
        SubscribeLocalEvent<MobJudgeHostileEvent>(OnJudgeHostile);
        SubscribeLocalEvent<WGCrewComponent, MobBravesGunfireEvent>(OnBravesGunfire);
        SubscribeLocalEvent<WGCrewComponent, MobRescueVetoEvent>(OnRescueVeto);
        SubscribeLocalEvent<WGCrewComponent, MobGearAwayVetoEvent>(OnGearAwayVeto);
    }

    /// <summary>Release duties that persist between plans so another hand can take over.</summary>
    private void OnCuffChange(Entity<WGCrewComponent> ent, ref CuffedStateChangeEvent args)
    {
        if (HasComp<ActorComponent>(ent) || !_numob.IsRestrained(ent))
            return;

        if (ent.Comp.Duty == WGCrewDuties.Pilot)
            _pilots.ReleaseHelm(ent);
        if (ent.Comp.Duty == WGCrewDuties.Gunnery)
            _gunners.Release(ent);
        _work.CancelWorker(ent);
    }

    /// <summary>A fit pilot or gunner fights the other ship from its console, not in a suit it walks off to fetch.</summary>
    private void OnGearAwayVeto(Entity<WGCrewComponent> ent, ref MobGearAwayVetoEvent args)
    {
        args.Cancelled |= ent.Comp.Duty is WGCrewDuties.Pilot or WGCrewDuties.Gunnery && !Relieved(ent);
    }

    /// <summary>
    /// A fit pilot or gunner keeps to its console under another ship's fire, and walks back to it through that fire,
    /// so a hit that breaks its hold on it or an errand away from it doesn't leave the console empty.
    /// </summary>
    private void OnBravesGunfire(Entity<WGCrewComponent> ent, ref MobBravesGunfireEvent args)
    {
        args.Braves |= ent.Comp.Duty is WGCrewDuties.Pilot or WGCrewDuties.Gunnery && !Relieved(ent);
    }

    /// <summary>
    /// A pilot or gunner keeps to its console and leaves the fallen to the others, and the task board puts breaches
    /// and fires before bodies.
    /// </summary>
    private void OnRescueVeto(Entity<WGCrewComponent> ent, ref MobRescueVetoEvent args)
    {
        args.Cancelled |= ent.Comp.Duty is WGCrewDuties.Pilot or WGCrewDuties.Gunnery && !Relieved(ent)
                          || !_board.MayRescue(ent);
    }

    /// <summary>Most distance from its duty console at which a pilot or gunner still counts as at it.</summary>
    private const float ConsoleReach = 3f;

    /// <summary>Whether the crewman mans its duty console, or stands within reach of it.</summary>
    public bool NearConsole(Entity<WGCrewComponent> ent)
    {
        if (HoldsConsole(ent))
            return true;

        EntityUid? console = ent.Comp.Duty switch
        {
            WGCrewDuties.Pilot => CompOrNull<WGPilotDutyComponent>(ent)?.Console,
            WGCrewDuties.Gunnery => CompOrNull<WGGunnerDutyComponent>(ent)?.Console,
            _ => null,
        };
        return console is { } at && !TerminatingOrDeleted(at)
               && _transform.InRange(Transform(ent).Coordinates, Transform(at).Coordinates, ConsoleReach);
    }

    /// <summary>Whether the crewman mans the console of its duty now.</summary>
    public bool HoldsConsole(Entity<WGCrewComponent> ent)
    {
        return ent.Comp.Duty switch
        {
            WGCrewDuties.Pilot => _pilots.IsAtHelm(ent),
            WGCrewDuties.Gunnery => TryComp<WGGunnerDutyComponent>(ent, out var gunner) && gunner.AtConsole,
            _ => false,
        };
    }

    /// <summary>Whether it is hurt past the point where it gives up a console (<see cref="WGCrewComponent.RelieveAt"/>).</summary>
    public bool Relieved(Entity<WGCrewComponent> ent)
    {
        return _numob.Hurt(ent) >= ent.Comp.RelieveAt;
    }

    /// <summary>
    /// The crewman's effective skill is one of numob's tuning traits; one who never fights also panics at an alarm
    /// (<see cref="WGCrewSystem.ShelterTrait"/>). Before them come his profile's traits and his ship's own
    /// (<see cref="WGCrewShipTraitsComponent"/>), which is how a faction's crews and one ship's crew differ.
    /// </summary>
    private void OnCollectTraits(Entity<WGCrewComponent> ent, ref MobCollectTraitsEvent args)
    {
        if (ent.Comp.Profile is { } id && _prototypes.TryIndex(id, out var profile))
            AddTraits(args.Traits, profile.Traits);
        if (_crew.HomeGrid(ent, ent.Comp) is { } home && TryComp<WGCrewShipTraitsComponent>(home, out var ship))
            AddTraits(args.Traits, ship.Traits);

        args.Traits.Add(WGCrewSkills.Of(ent.Comp).Trait);
        if (_crew.GetEngagement(ent) == MobEngagement.Never)
        {
            args.Traits.Add(WGCrewSystem.ShelterTrait);
            args.Traits.Add("WGCrewShelter");
        }
    }

    /// <summary>Adds the traits that exist; a name with no prototype is left out, and <c>CrewTraitsExist</c> fails it.</summary>
    private void AddTraits(List<ProtoId<MobTraitPrototype>> traits, List<string> names)
    {
        foreach (var name in names)
        {
            if (_prototypes.HasIndex<MobTraitPrototype>(name) && !traits.Contains(name))
                traits.Add(name);
        }
    }

    /// <summary>
    /// Ammunition that never runs out (<see cref="WGCrewComponent.InfiniteAmmo"/>) is its kit, not a trait. Its post is
    /// its leash home again, as new traits may have replaced the leash.
    /// </summary>
    private void OnTraitsApplied(Entity<WGCrewComponent> ent, ref MobTraitsAppliedEvent args)
    {
        if (TryComp<MobInventoryComponent>(ent, out var inventory))
            inventory.Bottomless = ent.Comp.InfiniteAmmo;
        _crew.SyncHome(ent, ent.Comp);
    }

    /// <summary>Prefix that keeps a crew's group name apart from the faction names other mobs group by.</summary>
    public const string GroupPrefix = "crew:";

    /// <summary>A crewman's numob group is its crew, on its post's grid when it has a post.</summary>
    private void OnGroupKey(Entity<WGCrewComponent> ent, ref MobGroupKeyEvent args)
    {
        if (string.IsNullOrEmpty(ent.Comp.Group))
            return;

        args.Name = GroupPrefix + ent.Comp.Group;
        if (ent.Comp.Post is { } post)
            args.Grid = post.EntityId;
    }

    /// <summary>
    /// Makes every crewman a numob mob whose hostiles go through the rules (<see cref="MobRulesComponent"/>), including
    /// a profile body that becomes crew after it spawned.
    /// </summary>
    private void OnStartup(Entity<WGCrewComponent> ent, ref ComponentStartup args)
    {
        EnsureComp<NumobComponent>(ent);
        EnsureComp<MobRulesComponent>(ent);
    }

    /// <summary>Friendly fire protection lets an autonomous crewman's rounds pass through its own crew.</summary>
    private void OnShotPassesAlly(Entity<WGCrewComponent> ent, ref MobShotPassesAllyEvent args)
    {
        if (!HasComp<ActorComponent>(ent) && _crew.SameCrew(ent, args.Ally))
            args.Passes = true;
    }

    /// <summary>A crewman run by the AI counts as allies exactly those its own weapons would spare.</summary>
    private void OnAllyCheck(Entity<WGCrewComponent> ent, ref MobAllyCheckEvent args)
    {
        if (!HasComp<ActorComponent>(ent))
            args.Ally = _friendlyFire.IsCrewAlly(ent, args.Other);
    }

    /// <summary>
    /// Adds its marked hostiles to the pass, wherever they are. An attack command's target is among them: numob's
    /// command claims it hostile under <see cref="MobCommandSystem.CommandAggro"/>.
    /// </summary>
    private void OnSenseHostiles(Entity<WGCrewComponent> ent, ref MobSenseHostilesEvent args)
    {
        var hostiles = args.Hostiles;
        _seen.Clear();
        _seen.UnionWith(hostiles);

        foreach (var target in _factions.GetHostiles(ent.Owner))
        {
            if (_seen.Add(target))
                hostiles.Add(target);
        }
    }

    /// <summary>The crew's rules of engagement: engaged, braced for (held) or left be.</summary>
    private void OnJudgeHostile(ref MobJudgeHostileEvent args)
    {
        if (!_crewQuery.HasComp(args.Mob))
            return;

        args.Rule(_weapons.Assess(args.Mob, args.Target) switch
        {
            WGCrewEngage.Engage => MobVerdict.Engage,
            WGCrewEngage.Brace => MobVerdict.Hold,
            _ => MobVerdict.Ignore,
        });
    }
}
