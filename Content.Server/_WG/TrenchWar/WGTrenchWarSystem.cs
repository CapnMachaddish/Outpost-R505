using System.Linq;
using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Bounds;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.PlanetNatives;
using Content.Shared.Examine;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Roles;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.TrenchWar;

/// <summary>
/// Runs the war on a trench world wherever players are: each party of players has squads of both armies on the fire
/// steps in front of it, brought up unseen and raiding by turns. Far from every player nothing is fielded.
/// </summary>
public sealed partial class WGTrenchWarSystem : EntitySystem
{
    private static readonly ProtoId<WGCrewRolePrototype> SoldierRole = "WGCrewMarine";
    private static readonly SoundSpecifier Whistle = new SoundCollectionSpecifier("TrenchWhistle");
    private static readonly SoundSpecifier Incoming = new SoundPathSpecifier("/Audio/Effects/explosionfar.ogg");
    private static readonly TimeSpan ThinkEvery = TimeSpan.FromSeconds(2);

    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private ExplosionSystem _explosions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCrewAccessSystem _crewAccess = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGSquadSystem _squads = default!;
    [Dependency] private WGTrenchWorldSystem _world = default!;

    private List<(EntityUid Uid, WGTrenchWarComponent War, WGTrenchFrontComponent Front)> _wars = new();
    private List<Vector2> _players = new();

    /// <summary>The same players as eyes: where each is, how far it sees and whether walls block its sight.</summary>
    private List<(Vector2 At, float Reach, bool Walls)> _eyes = new();

    /// <summary>The parties the war is being fought round this think, the largest first.</summary>
    private List<Vector2> _parties = new();

    /// <summary>The layers of air over the ground being thought about.</summary>
    private HashSet<EntityUid> _above = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSquadArrivedEvent>(OnArrived);
        SubscribeLocalEvent<WGSquadWithdrewEvent>(OnWithdrew);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        _wars.Clear();
        var query = EntityQueryEnumerator<WGTrenchWarComponent, WGTrenchFrontComponent>();
        while (query.MoveNext(out var uid, out var war, out var front))
        {
            if (front.Laid && war.Armies.Count >= 2 && HasComp<WGPlanetPreloadedComponent>(uid) && !Paused(uid))
                _wars.Add((uid, war, front));
        }

        foreach (var (uid, war, front) in _wars)
        {
            Shell(uid, war, front, now);
            if (now < war.NextThink)
                continue;

            war.NextThink = now + ThinkEvery;
            Think(uid, war, front, now);
        }
    }

    /// <summary>The squads a war has in the field for one side, for whoever wants to count them.</summary>
    public int SquadsOf(WGTrenchWarComponent war, int side) => war.Squads.Count(squad => squad.Side == side);

    private void Think(EntityUid ground, WGTrenchWarComponent war, WGTrenchFrontComponent front, TimeSpan now)
    {
        Players(ground);
        if (!war.Begun)
        {
            if (_players.Count == 0)
                return;

            // Which army holds which side is settled by the world's seed, as its trenches are.
            war.Begun = true;
            if ((front.Seed & 1) == 1)
                war.Holder = new[] { 1, 0 };
            war.NextRaid[0] = now + TimeSpan.FromSeconds(_random.NextFloat(70f, 130f));
            war.NextRaid[1] = war.NextRaid[0] + TimeSpan.FromSeconds(_random.NextFloat(90f, 160f));
            war.NextShell = now + TimeSpan.FromSeconds(_random.NextFloat(war.ShellMin, war.ShellMax));
        }

        war.Squads.RemoveAll(squad => TerminatingOrDeleted(squad.Squad));
        StandDown(war);
        Fallen(ground, war, now);
        if (_players.Count == 0)
            return;

        _parties.Clear();
        _parties.AddRange(Gather(_players, war.Party, war.Parties));
        foreach (var squad in war.Squads)
        {
            squad.Party = PartyOf(war, squad.Home);
        }

        for (var side = 0; side < 2; side++)
        {
            BringUp(ground, war, front, side, now);
            Raid(ground, war, front, side, now);
        }

        foreach (var squad in war.Squads)
        {
            Tend(ground, war, front, squad, now);
        }
    }

    /// <summary>
    /// Where the players on a ground are who are not dead, in its tiles' frame, and how far each sees; those flying low
    /// over it count. With none left, the last who were there are remembered a while, so the war does not stop.
    /// </summary>
    private void Players(EntityUid ground)
    {
        _players.Clear();
        _eyes.Clear();
        _above.Clear();
        var networks = EntityQueryEnumerator<WGPlanetNetworkComponent>();
        while (networks.MoveNext(out _, out var network))
        {
            if (network.GroundMap == ground)
                _above.UnionWith(network.Layers);
        }

        _above.Remove(ground);
        var war = CompOrNull<WGTrenchWarComponent>(ground);
        var view = war?.View ?? 0f;
        var actors = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (actors.MoveNext(out var uid, out _, out var xform))
        {
            // A man down is still there, and still watching.
            if (xform.MapUid is not { } map || !HasComp<MobStateComponent>(uid) || _mobs.IsDead(uid))
                continue;

            var flying = _above.Contains(map);
            if (map != ground && !flying)
                continue;

            var at = _transform.GetWorldPosition(xform);
            var eye = CompOrNull<EyeComponent>(uid);
            var zoom = eye == null ? 1f : MathF.Max(1f, MathF.Max(eye.Zoom.X, eye.Zoom.Y));
            // A scope pushes the eye off its owner; from the air the view is wider and no bank hides anything.
            var pushed = eye?.Offset ?? Vector2.Zero;
            var reach = view * zoom * (flying ? war?.AirView ?? 1f : 1f) + pushed.Length();
            _players.Add(at);
            _eyes.Add((at, reach, !flying && (eye?.DrawFov ?? true)));
        }

        if (war == null)
            return;

        var now = _timing.CurTime;
        if (_players.Count > 0)
        {
            war.Last.Clear();
            war.Last.AddRange(_eyes);
            war.LastSeen = now;
        }
        else if (war.Begun && now < war.LastSeen + TimeSpan.FromSeconds(war.Linger))
        {
            foreach (var eye in war.Last)
            {
                _players.Add(eye.At);
                _eyes.Add(eye);
            }
        }
    }

    /// <summary>
    /// Gathers players into parties by distance from a party's middle, largest first, keeping no more than the war is
    /// fought round.
    /// </summary>
    public static List<Vector2> Gather(IReadOnlyList<Vector2> players, float reach, int most)
    {
        var parties = new List<(Vector2 Middle, int Count)>();
        foreach (var player in players)
        {
            var joined = false;
            for (var i = 0; i < parties.Count && !joined; i++)
            {
                var (middle, count) = parties[i];
                if ((player - middle).Length() > reach)
                    continue;

                parties[i] = ((middle * count + player) / (count + 1), count + 1);
                joined = true;
            }

            if (!joined)
                parties.Add((player, 1));
        }

        return parties.OrderByDescending(party => party.Count).Take(Math.Max(0, most)).Select(party => party.Middle).ToList();
    }

    /// <summary>The party a place is nearest, or -1 when none is near enough to be fought over.</summary>
    private int PartyOf(WGTrenchWarComponent war, Vector2 at)
    {
        var nearest = -1;
        var best = war.Forget;
        for (var i = 0; i < _parties.Count; i++)
        {
            var distance = (_parties[i] - at).Length();
            if (distance >= best)
                continue;

            best = distance;
            nearest = i;
        }

        return nearest;
    }

    /// <summary>
    /// Whether any living player on a ground is close to a place, or has it in view with nothing solid between.
    /// </summary>
    public bool InSight(EntityUid ground, Vector2 at)
    {
        Players(ground);
        return TryComp<WGTrenchWarComponent>(ground, out var war) && Seen(ground, war, at);
    }

    private bool Seen(EntityUid ground, WGTrenchWarComponent war, Vector2 at)
    {
        var map = Transform(ground).MapID;
        foreach (var (eye, reach, walls) in _eyes)
        {
            var distance = (eye - at).Length();
            if (distance < war.Near)
                return true;

            if (distance > reach)
                continue;

            if (!walls || _examine.InRangeUnOccluded(new MapCoordinates(eye, map), new MapCoordinates(at, map), reach, null))
                return true;
        }

        return false;
    }

    private float NearestPlayer(Vector2 at)
    {
        var nearest = float.MaxValue;
        foreach (var player in _players)
        {
            nearest = MathF.Min(nearest, (player - at).Length());
        }

        return nearest;
    }

    private Vector2 WorldOf(EntityUid ground, WGTrenchFrontComponent front, Vector2i cell)
    {
        return _transform.ToMapCoordinates(_world.Coordinates(ground, front, cell)).Position;
    }

    /// <summary>Forgets every squad no player is anywhere near: its men are taken off the field unseen.</summary>
    private void StandDown(WGTrenchWarComponent war)
    {
        for (var i = war.Squads.Count - 1; i >= 0; i--)
        {
            var entry = war.Squads[i];
            if (!TryComp<WGSquadComponent>(entry.Squad, out var squad))
                continue;

            var near = false;
            foreach (var uid in squad.Members)
            {
                if (!TerminatingOrDeleted(uid) && NearestPlayer(_transform.GetWorldPosition(uid)) < war.Forget)
                {
                    near = true;
                    break;
                }
            }

            if (near && _players.Count > 0)
                continue;

            foreach (var uid in squad.Members.ToArray())
            {
                Discharge(uid, war);
            }

            QueueDel(entry.Squad);
            war.Squads.RemoveAt(i);
        }
    }

    /// <summary>
    /// Keeps a side's squads up to number in front of every party: formed on the reserve line out of sight, then sent
    /// to free fire steps.
    /// </summary>
    private void BringUp(EntityUid ground, WGTrenchWarComponent war, WGTrenchFrontComponent front, int side, TimeSpan now)
    {
        var works = front.Plan.Sides[side];
        var army = war.Armies[war.Holder[side]];

        // Squads still forming get their next men first.
        var forming = false;
        foreach (var entry in war.Squads)
        {
            if (entry.Side != side || entry.Pending <= 0 || !TryComp<WGSquadComponent>(entry.Squad, out var squad))
                continue;

            // Someone has come in sight of where it gathers: the rest come up elsewhere, or wait. A squad left
            // waiting doesn't hold up the rest of its side.
            if (Seen(ground, war, WorldOf(ground, front, entry.Muster)))
            {
                if (Muster(ground, war, front, works, entry.Home) is not { } elsewhere)
                    continue;

                entry.Muster = elsewhere;
            }

            forming = true;

            for (var i = 0; i < 2 && entry.Pending > 0; i++, entry.Pending--)
            {
                if (Field(ground, front, army, entry.Muster, false) is { } man)
                    _squads.Join((entry.Squad, squad), man);
            }
        }

        if (forming || works.FireSteps.Count == 0)
            return;

        var raised = false;
        for (var party = 0; party < _parties.Count; party++)
        {
            var focus = _parties[party];
            var held = war.Squads.Count(squad => squad.Side == side && squad.Party == party);
            // A squad well along the line may be nearest this party and still leave the trench before it empty.
            var bare = !war.Squads.Any(squad => squad.Side == side && (squad.Home - focus).Length() < war.Party);
            if (held >= war.SquadsPerSide && !bare)
                continue;

            var steps = FreeSteps(ground, war, front, side, focus, war.SquadSize);
            if (steps.Count == 0)
                continue;

            // A stretch of the line too far off to be anyone's yet: manned when someone comes nearer.
            var home = WorldOf(ground, front, works.FireSteps[steps[0]].Tile);
            if (NearestPlayer(home) >= war.Forget)
                continue;

            // Nor is it bare when the line itself is that far off, as for players well behind it.
            bare &= (home - focus).Length() < war.Party;
            if (held >= war.SquadsPerSide && !bare)
                continue;

            // Far enough off and unseen, the squad is already there, holding its steps: one such squad a think.
            if (steps.All(step => Unwatched(ground, war, WorldOf(ground, front, works.FireSteps[step].Tile))))
            {
                if (Field(ground, front, army, works.FireSteps[steps[0]].Tile, true) is not { } first)
                    continue;

                var standing = _squads.Form(ground, army.Voice);
                _squads.Join(standing, first);
                for (var man = 1; man < war.SquadSize; man++)
                {
                    if (Field(ground, front, army, works.FireSteps[steps[Math.Min(man, steps.Count - 1)]].Tile, false) is { } soldier)
                        _squads.Join(standing, soldier);
                }

                war.Squads.Add(new WGTrenchSquad { Squad = standing, Side = side, Steps = steps, Muster = works.FireSteps[steps[0]].Tile, Home = home, Party = party });
                _squads.Command(standing, WGSquadOrder.Hold, posts: Posts(ground, front, works, steps), rally: Rally(ground, front, works, focus));
                break;
            }

            // Otherwise it comes up from the rear. The wait between squads paces a party's second and later ones: one
            // with nobody in front of it is served at once.
            if (held > 0 && !bare && now < war.NextReinforce[side])
                continue;

            if (Muster(ground, war, front, works, focus) is not { } from || Field(ground, front, army, from, true) is not { } leader)
                continue;

            var squad = _squads.Form(ground, army.Voice);
            _squads.Join(squad, leader);
            war.Squads.Add(new WGTrenchSquad
            {
                Squad = squad,
                Side = side,
                Steps = steps,
                Muster = from,
                Home = home,
                Party = party,
                Pending = war.SquadSize - 1,
            });
            _squads.Command(squad, WGSquadOrder.Hold, posts: Posts(ground, front, works, steps), rally: Rally(ground, front, works, focus));
            raised = true;
        }

        if (raised)
            war.NextReinforce[side] = now + TimeSpan.FromSeconds(_random.NextFloat(18f, 30f));
    }

    /// <summary>Whether a place is far enough from every player, and out of their sight, for men to be put there.</summary>
    private bool Unwatched(EntityUid ground, WGTrenchWarComponent war, Vector2 at)
    {
        return NearestPlayer(at) >= war.Standing && !Seen(ground, war, at);
    }

    /// <summary>
    /// The point on a side's reserve or support line nearest a place that no player is close to or can see, no farther
    /// than a squad is remembered.
    /// </summary>
    private Vector2i? Muster(EntityUid ground, WGTrenchWarComponent war, WGTrenchFrontComponent front, WGTrenchSide works, Vector2 focus)
    {
        Vector2i? muster = null;
        var best = war.Forget;
        foreach (var cell in works.Rear.Concat(works.Support))
        {
            var at = WorldOf(ground, front, cell);
            var distance = (at - focus).Length();
            // Well back from everyone, so they come up the trench and are not found standing round a player. The sight
            // check last: it is the dear one, and only places that would be the nearest yet reach it.
            if (distance >= best || !Unwatched(ground, war, at))
                continue;

            best = distance;
            muster = cell;
        }

        return muster;
    }

    /// <summary>The fire steps of a side nearest a point that no squad of the war holds, as indexes.</summary>
    private List<int> FreeSteps(EntityUid ground, WGTrenchWarComponent war, WGTrenchFrontComponent front, int side, Vector2 focus, int count)
    {
        var works = front.Plan.Sides[side];
        var taken = new HashSet<int>();
        foreach (var entry in war.Squads)
        {
            if (entry.Side == side)
                taken.UnionWith(entry.Steps);
        }

        // Every other step, so a squad is strung along its bays and not shoulder to shoulder.
        return Enumerable.Range(0, works.FireSteps.Count)
            .Where(i => i % 2 == 0 && !taken.Contains(i))
            .OrderBy(i => (WorldOf(ground, front, works.FireSteps[i].Tile) - focus).LengthSquared())
            .Take(count)
            .ToList();
    }

    private List<EntityCoordinates> Posts(EntityUid ground, WGTrenchFrontComponent front, WGTrenchSide works, List<int> steps)
    {
        return steps.Select(i => _world.Coordinates(ground, front, works.FireSteps[i].Tile)).ToList();
    }

    /// <summary>The point on a side's support line nearest a place: where its squads fall back to.</summary>
    private EntityCoordinates? Rally(EntityUid ground, WGTrenchFrontComponent front, WGTrenchSide works, Vector2 near)
    {
        if (works.Support.Count == 0)
            return null;

        var cell = works.Support.MinBy(cell => (WorldOf(ground, front, cell) - near).LengthSquared());
        return _world.Coordinates(ground, front, cell);
    }

    /// <summary>One soldier of an army, standing on a tile of the plan, with its kit, its name and its side.</summary>
    public EntityUid? Field(EntityUid ground, WGTrenchFrontComponent front, WGTrenchArmy army, Vector2i cell, bool leader)
    {
        if (!_proto.TryIndex(army.Profile, out var profile))
            return null;

        var post = _world.Coordinates(ground, front, cell);
        var body = profile.Bodies.Count > 0 ? _random.Pick(profile.Bodies) : (EntProtoId?) null;
        string? name = null;
        if (profile.FirstNames is { } firstId && profile.LastNames is { } lastId
            && _proto.TryIndex(firstId, out var first) && _proto.TryIndex(lastId, out var last)
            && first.Values.Count > 0 && last.Values.Count > 0)
            name = $"{_random.Pick(first.Values)} {_random.Pick(last.Values)}";

        if (_crew.SpawnCrewman(SoldierRole, post, string.Empty, leader ? army.Leader : army.Rifleman, body, name, army.Profile) is not { } uid)
            return null;

        // His army's own rank, in place of the crew role's, on his name and on his card.
        if (name != null && (leader ? army.LeaderTitle : army.RiflemanTitle) is { } rank)
        {
            var title = Loc.GetString(rank);
            _metadata.SetEntityName(uid, Loc.GetString("wg-crew-name-format", ("title", title), ("name", name)));
            _crewAccess.Label(uid, name, title);
        }

        if (profile.Components.Count > 0)
            EntityManager.AddComponents(uid, profile.Components);
        if (TryComp<WGCrewComponent>(uid, out var crew))
        {
            // Old hands lead; one man in four is fresh off the transports.
            crew.Skill = leader ? WGCrewSkill.Veteran : _random.Prob(0.25f) ? WGCrewSkill.Green : WGCrewSkill.Regular;
            _crew.Apply((uid, crew));
        }

        EnsureComp<NpcFactionMemberComponent>(uid);
        _factions.ClearFactions(uid, false);
        _factions.AddFaction(uid, army.Faction);
        // The world's other NPCs keep a truce among themselves; these two armies are here to kill each other.
        RemComp<WGPlanetNativeComponent>(uid);
        var soldier = EnsureComp<WGTrenchSoldierComponent>(uid);
        soldier.Ground = ground;
        soldier.Kit = _inventory.GetHandOrInventoryEntities(uid).ToList();
        return uid;
    }

    /// <summary>A side's turn to raid: in front of every party, one of its squads goes over the top.</summary>
    private void Raid(EntityUid ground, WGTrenchWarComponent war, WGTrenchFrontComponent front, int side, TimeSpan now)
    {
        if (now < war.NextRaid[side])
            return;

        var went = false;
        for (var party = 0; party < _parties.Count; party++)
        {
            went |= RaidBefore(ground, war, front, side, party, now);
        }

        // Nobody fit to go anywhere: look again soon.
        war.NextRaid[side] = now + TimeSpan.FromSeconds(went ? _random.NextFloat(war.RaidMin, war.RaidMax) : 20f);
    }

    /// <summary>
    /// Sends a side's steadiest squad in front of a party to raid the trench opposite behind a short barrage. Returns
    /// whether one went.
    /// </summary>
    private bool RaidBefore(EntityUid ground, WGTrenchWarComponent war, WGTrenchFrontComponent front, int side, int party, TimeSpan now)
    {
        var focus = _parties[party];
        var enemy = front.Plan.Sides[1 - side];
        WGTrenchSquad? pick = null;
        WGSquadComponent? chosen = null;
        var best = float.MaxValue;
        foreach (var entry in war.Squads)
        {
            if (entry.Side != side || entry.Party != party || entry.Raiding || entry.Pending > 0 || entry.RestUntil != null
                || !TryComp<WGSquadComponent>(entry.Squad, out var squad) || squad.Order != WGSquadOrder.Hold
                || squad.Posture != WGSquadPosture.Calm)
                continue;

            var men = _squads.Standing(squad);
            if (men.Count < Math.Max(3, war.SquadSize - 1))
                continue;

            var distance = (_transform.GetWorldPosition(men[0]) - focus).LengthSquared();
            if (distance >= best)
                continue;

            best = distance;
            pick = entry;
            chosen = squad;
        }

        if (pick == null || chosen == null || enemy.FireSteps.Count == 0)
            return false;

        var raiders = new Entity<WGSquadComponent>(pick.Squad, chosen);
        var from = _transform.GetWorldPosition(_squads.Standing(chosen)[0]);
        var target = Enumerable.Range(0, enemy.FireSteps.Count)
            .OrderBy(i => (WorldOf(ground, front, enemy.FireSteps[i].Tile) - from).LengthSquared())
            .Take(war.SquadSize)
            .ToList();
        var objective = enemy.FireSteps[target[0]].Tile;

        pick.Raiding = true;
        pick.ReturnAt = null;
        _squads.Command(raiders, WGSquadOrder.Assault, _world.Coordinates(ground, front, objective),
            target.Select(i => _world.Coordinates(ground, front, enemy.FireSteps[i].Tile)).ToList());
        _squads.Signal(raiders, Whistle, "assault");

        // The barrage walks along the trench they are going for, and lifts before they get there.
        for (var i = 0; i < 7; i++)
        {
            var cell = enemy.FireSteps[target[_random.Next(target.Count)]].Tile
                + new Vector2i(_random.Next(-4, 5), _random.Next(-4, 5));
            war.Barrage.Add((now + TimeSpan.FromSeconds(1.5 + i * 1.4 + _random.NextFloat(0f, 0.8f)), cell));
        }

        return true;
    }

    /// <summary>What each squad in the field is owed: a raider's recall, a rested squad's way back up.</summary>
    private void Tend(EntityUid ground, WGTrenchWarComponent war, WGTrenchFrontComponent front, WGTrenchSquad entry, TimeSpan now)
    {
        if (!TryComp<WGSquadComponent>(entry.Squad, out var squad))
            return;

        var works = front.Plan.Sides[entry.Side];
        var men = _squads.Standing(squad);
        if (men.Count == 0)
            return;

        var at = _transform.GetWorldPosition(men[0]);
        if (entry.Raiding && entry.ReturnAt is { } recall && now >= recall)
        {
            // Home the way they came: back to their own support line, then up to their steps again.
            entry.ReturnAt = null;
            _squads.Command((entry.Squad, squad), WGSquadOrder.Withdraw, rally: Rally(ground, front, works, at));
            return;
        }

        if (entry.RestUntil is { } rested && now >= rested)
        {
            entry.RestUntil = null;
            entry.Raiding = false;
            _squads.Command((entry.Squad, squad), WGSquadOrder.Hold, posts: Posts(ground, front, works, entry.Steps),
                rally: Rally(ground, front, works, at));
        }
    }

    private void OnArrived(ref WGSquadArrivedEvent args)
    {
        if (Find(args.Squad) is not { } found || !found.Entry.Raiding)
            return;

        found.Entry.ReturnAt = _timing.CurTime + TimeSpan.FromSeconds(found.War.RaidHold);
    }

    private void OnWithdrew(ref WGSquadWithdrewEvent args)
    {
        if (Find(args.Squad) is not { } found)
            return;

        // Back in its own support line: a breather, then up to the fire steps again.
        found.Entry.ReturnAt = null;
        found.Entry.RestUntil = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(40f, 70f));
    }

    private (WGTrenchWarComponent War, WGTrenchSquad Entry)? Find(EntityUid squad)
    {
        var wars = EntityQueryEnumerator<WGTrenchWarComponent>();
        while (wars.MoveNext(out _, out var war))
        {
            foreach (var entry in war.Squads)
            {
                if (entry.Squad == squad)
                    return (war, entry);
            }
        }

        return null;
    }

    /// <summary>Lands whatever shells are due: a barrage's, and now and then a stray one into no-man's-land.</summary>
    private void Shell(EntityUid ground, WGTrenchWarComponent war, WGTrenchFrontComponent front, TimeSpan now)
    {
        if (war.Barrage.Count > 0)
            Players(ground);

        for (var i = war.Barrage.Count - 1; i >= 0; i--)
        {
            if (now < war.Barrage[i].At)
                continue;

            // A barrage falls on the trench, not on a player's head: a shell that close is a dud.
            if (NearestPlayer(WorldOf(ground, front, war.Barrage[i].Cell)) >= war.BarrageClear)
                Burst(ground, front, war.Barrage[i].Cell, 55f);
            war.Barrage.RemoveAt(i);
        }

        if (!war.Begun || now < war.NextShell)
            return;

        war.NextShell = now + TimeSpan.FromSeconds(_random.NextFloat(war.ShellMin, war.ShellMax));
        Players(ground);
        if (_players.Count == 0 || front.Plan.Front.Count == 0)
            return;

        // Somewhere along the middle of no-man's-land within earshot of a player, never right on top of one.
        var player = _random.Pick(_players);
        var near = front.Plan.Front
            .Where(cell => (WorldOf(ground, front, cell) - player).Length() < 45f)
            .ToList();
        if (near.Count == 0)
            return;

        var target = _random.Pick(near) + new Vector2i(_random.Next(-6, 7), _random.Next(-6, 7));
        if (NearestPlayer(WorldOf(ground, front, target)) < 7f)
            return;

        Burst(ground, front, target, 40f);
    }

    private void Burst(EntityUid ground, WGTrenchFrontComponent front, Vector2i cell, float intensity)
    {
        var at = _world.Coordinates(ground, front, cell);
        _audio.PlayPvs(Incoming, at);
        _explosions.QueueExplosion(at, "Default", intensity, 4f, 9f, null, tileBreakScale: 0f, maxTileBreak: 0,
            canCreateVacuum: false, addLog: false);
    }
}
