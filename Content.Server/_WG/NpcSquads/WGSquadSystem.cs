using System.Linq;
using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcSquads;

/// <summary>
/// Squads of NPC crewmen that fight as one: twice a second a squad decides what to do and tells each man where to stand
/// or run. The men's own brains (NpcCrew) do the fighting.
/// </summary>
public sealed partial class WGSquadSystem : EntitySystem
{
    public const string SquadPrototype = "WGSquad";
    public const string RootTask = "WGSquadCompound";

    private static readonly TimeSpan ThinkEvery = TimeSpan.FromSeconds(0.5);

    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private WGCrewWeaponSystem _weapons = default!;

    private List<Entity<WGSquadComponent>> _squads = new();

    public override void Initialize()
    {
        base.Initialize();
        InitializeVoice();
        SubscribeLocalEvent<WGSquadMemberComponent, ComponentShutdown>(OnMemberShutdown);
    }

    /// <summary>Forms a squad on a map, with nobody in it yet.</summary>
    public Entity<WGSquadComponent> Form(EntityUid map, string voice)
    {
        var uid = SpawnAttachedTo(SquadPrototype, new EntityCoordinates(map, Vector2.Zero));
        var squad = EnsureComp<WGSquadComponent>(uid);
        squad.Voice = voice;
        squad.NextThink = _timing.CurTime + ThinkEvery * _random.NextFloat();
        squad.NextIdle = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(20f, 70f));
        return (uid, squad);
    }

    /// <summary>Puts a crewman in a squad, in its smaller fire team; the first man in leads.</summary>
    public void Join(Entity<WGSquadComponent> squad, EntityUid uid)
    {
        if (squad.Comp.Members.Contains(uid))
            return;

        var member = EnsureComp<WGSquadMemberComponent>(uid);
        member.Squad = squad;
        member.Team = squad.Comp.Members.Count(m => CompOrNull<WGSquadMemberComponent>(m)?.Team == 0)
            <= squad.Comp.Members.Count / 2 ? 0 : 1;
        squad.Comp.Members.Add(uid);
        squad.Comp.Strength = Math.Max(squad.Comp.Strength, squad.Comp.Members.Count);
        squad.Comp.Leader ??= uid;

        if (TryComp<WGCrewComponent>(uid, out var crew))
        {
            // What one man sees the squad knows, and nobody else.
            crew.Group = $"squad-{squad.Owner.Id}";
            // He goes where the squad sends him and holds there; the squad, not each man, decides to go after anyone.
            crew.Pursues = false;
            _crew.Apply((uid, crew));
        }

        if (TryComp<HTNComponent>(uid, out var htn))
        {
            htn.RootTask = new HTNCompoundTask { Task = RootTask };
            _htn.Replan(htn);
        }
    }

    /// <summary>Gives a squad its order. Posts are where it stands while holding; the objective is where it goes.</summary>
    public void Command(Entity<WGSquadComponent> squad, WGSquadOrder order, EntityCoordinates? objective = null,
        List<EntityCoordinates>? posts = null, EntityCoordinates? rally = null)
    {
        squad.Comp.Order = order;
        squad.Comp.Objective = objective;
        squad.Comp.Arrived = false;
        if (posts != null)
            squad.Comp.Posts = posts;
        if (rally != null)
            squad.Comp.Rally = rally;

        // Out of a fight the new order starts at once; in one, the next think works it in.
        if (squad.Comp.Posture is WGSquadPosture.Calm or WGSquadPosture.Withdrawing)
            SetPosture(squad, order == WGSquadOrder.Withdraw ? WGSquadPosture.Withdrawing : WGSquadPosture.Calm);
        squad.Comp.NextThink = _timing.CurTime;
    }

    /// <summary>The squad's men who are on their feet.</summary>
    public List<EntityUid> Standing(WGSquadComponent squad)
    {
        var standing = new List<EntityUid>(squad.Members.Count);
        foreach (var uid in squad.Members)
        {
            if (!TerminatingOrDeleted(uid) && _mobs.IsAlive(uid))
                standing.Add(uid);
        }

        return standing;
    }

    /// <summary>The squad a crewman belongs to, if any.</summary>
    public bool TryGetSquad(EntityUid uid, out Entity<WGSquadComponent> squad)
    {
        squad = default;
        if (!TryComp<WGSquadMemberComponent>(uid, out var member) || !TryComp<WGSquadComponent>(member.Squad, out var comp))
            return false;

        squad = (member.Squad, comp);
        return true;
    }

    private void OnMemberShutdown(Entity<WGSquadMemberComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<WGSquadComponent>(ent.Comp.Squad, out var squad))
            squad.Members.Remove(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        UpdateVoice(now);

        _squads.Clear();
        var query = EntityQueryEnumerator<WGSquadComponent>();
        while (query.MoveNext(out var uid, out var squad))
        {
            if (now >= squad.NextThink && !Paused(uid))
                _squads.Add((uid, squad));
        }

        foreach (var squad in _squads)
        {
            squad.Comp.NextThink = now + ThinkEvery;
            Think(squad, now);
        }
    }

    /// <summary>Where the middle of a group of men is, on the map.</summary>
    private Vector2 Centre(List<EntityUid> men)
    {
        var sum = Vector2.Zero;
        foreach (var uid in men)
        {
            sum += _transform.GetWorldPosition(uid);
        }

        return men.Count == 0 ? sum : sum / men.Count;
    }

    /// <summary>
    /// A tile a man can stand on at or near a point of a map: its own, else the nearest clear one within two tiles.
    /// </summary>
    private EntityCoordinates Footing(EntityUid map, Vector2 world)
    {
        var at = new EntityCoordinates(map, Vector2.Transform(world, _transform.GetInvWorldMatrix(map)));
        if (!TryComp<MapGridComponent>(map, out var grid))
            return at;

        var origin = _maps.CoordinatesToTile(map, grid, at);
        for (var ring = 0; ring <= 2; ring++)
        {
            for (var dx = -ring; dx <= ring; dx++)
            for (var dy = -ring; dy <= ring; dy++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring)
                    continue;

                var tile = origin + new Vector2i(dx, dy);
                if (!_maps.TryGetTileRef(map, grid, tile, out var turf) || turf.Tile.IsEmpty
                    || _turf.IsTileBlocked(map, tile, CollisionGroup.Impassable | CollisionGroup.MidImpassable, grid))
                    continue;

                return _maps.GridTileToLocal(map, grid, tile);
            }
        }

        return at;
    }

    /// <summary>Sends a man somewhere at once, ahead of his fight, for at most so long.</summary>
    private void Send(EntityUid uid, EntityCoordinates to, float seconds, float range = 1.2f)
    {
        if (!TryComp<WGSquadMemberComponent>(uid, out var member))
            return;

        var fresh = member.MoveOrder == null || !member.MoveOrder.Value.TryDistance(EntityManager, to, out var moved) || moved > 1.5f;
        member.MoveOrder = to;
        member.MoveRange = range;
        member.MoveUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        // His plan is whatever he was doing; a new destination has to break into it.
        if (fresh && TryComp<HTNComponent>(uid, out var htn))
            _htn.Replan(htn);
    }

    /// <summary>Lets a man off his move order, so he fights or goes to his post again.</summary>
    private void Release(EntityUid uid)
    {
        if (!TryComp<WGSquadMemberComponent>(uid, out var member) || member.MoveOrder == null)
            return;

        member.MoveOrder = null;
        if (!TryComp<HTNComponent>(uid, out var htn))
            return;

        // He may be mid-run on the order just lifted: stop that plan, or he finishes it first.
        if (htn.Plan != null)
        {
            _htn.ShutdownPlan(htn);
            htn.Plan = null;
        }

        _htn.Replan(htn);
    }

    /// <summary>Whether a man has reached the spot he was sent to, or has no order.</summary>
    private bool There(EntityUid uid)
    {
        if (!TryComp<WGSquadMemberComponent>(uid, out var member) || member.MoveOrder is not { } order)
            return true;

        return _timing.CurTime >= member.MoveUntil
            || Transform(uid).Coordinates.TryDistance(EntityManager, order, out var distance) && distance <= member.MoveRange + 0.6f;
    }

    private void SetPosture(Entity<WGSquadComponent> squad, WGSquadPosture posture)
    {
        if (squad.Comp.Posture == posture)
            return;

        squad.Comp.Posture = posture;
        squad.Comp.PostureSince = _timing.CurTime;
    }
}
