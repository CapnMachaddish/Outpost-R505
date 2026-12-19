using System.Linq;
using System.Numerics;
using Content.Server._WG.Administration.Systems;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Administration;
using Content.Server.Spawners.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob.Ship;

/// <summary>
/// Sets up a ship crew playtest: a crewed ship to board with a kitted ship for the admin, two crewed ships that
/// attack each other, or a brawl of several crewed ships in a ring, each attacking the nearest of another side.
/// </summary>
[AdminCommand(AdminFlags.Debug)]
public sealed partial class NumobCrewCommand : LocalizedEntityCommands
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private AdminVesselSpawnSystem _vessels = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private WGCrewObjectiveSystem _objectives = default!;
    [Dependency] private WGCrewSetupSystem _setup = default!;
    [Dependency] private GridPowerSystem _power = default!;
    [Dependency] private WGCrewWorkSystem _work = default!;

    private const string DefaultVessel = "WGDredger";
    private const string BoardProfile = "WGCrewProfileMercenary";
    private const string FightProfileA = "WGCrewProfileTsf";
    private const string FightProfileB = "WGCrewProfilePdv";

    /// <summary>The ships a fight uses when none are named: each side's largest crewed hull.</summary>
    private const string FightVesselA = "WGChengdu";
    private const string FightVesselB = "WGJupiter";

    /// <summary>Deckhands aboard each ship of a fight.</summary>
    private const int FightDeckhands = 12;
    private const string GroupPrefix = "numobcrew";
    private const string Crate = "CrateGenericSteel";
    private const string CrateContainer = "entity_storage";
    private const int Deckhands = 4;

    private static readonly Vector2 BoardOffset = new(0f, 150f);
    private static readonly Vector2 PlayerOffset = new(60f, 0f);
    private static readonly Vector2 FightOffsetA = new(-350f, 400f);
    private static readonly Vector2 FightOffsetB = new(350f, 400f);

    private static readonly string[] Subcommands = { "board", "fight", "brawl", "ship", "drain", "clear" };

    /// <summary>Ships in a brawl unless a count is given.</summary>
    private const int BrawlCount = 6;

    /// <summary>Most ships a brawl spawns.</summary>
    private const int BrawlMax = 16;

    /// <summary>Deckhands aboard each ship of a brawl.</summary>
    private const int BrawlDeckhands = 6;

    /// <summary>Room each ship takes on the brawl ring, in tiles, and the ring's least radius.</summary>
    private const float BrawlSpacing = 70f;
    private const float BrawlMinRadius = 40f;

    /// <summary>Most spacings a brawl ship moves out along its spoke to find clear space.</summary>
    private const int BrawlFreeSteps = 30;

    private List<Entity<MapGridComponent>> _grids = new();

    /// <summary>Ships spawned with the ship subcommand, each its own crew.</summary>
    private int _ships;

    /// <summary>The sides of a brawl when no profile is given, each its own faction.</summary>
    private static readonly string[] BrawlProfiles = { "WGCrewProfileTsf", "WGCrewProfilePdv", "WGCrewProfilePirate" };

    /// <summary>
    /// Hulls a brawl cycles through when no vessel is given: ones that carry numob crews in the game, small to capital.
    /// Missing ones are skipped.
    /// </summary>
    private static readonly string[] BrawlVessels =
    {
        "Tick", "Kresta", "Piva", "QJ271", "Seax", "Triage", "Metis", "Kalisto", "WGAkula", "Sekunda", "Fenrir", "Garm",
        "Zhuangzi", "Layak", "Pelican", "Xinhua", "WGHammerhead", "Saturn", "WGAdsWyvern",
    };

    /// <summary>The faction and company a profile's crews fly under in the encounters.</summary>
    private static readonly Dictionary<string, (string Faction, string Company)> Flags = new()
    {
        ["WGCrewProfileTsf"] = ("TSFMC", "TSF"),
        ["WGCrewProfilePdv"] = ("WGPdvNavy", "PDV"),
        ["WGCrewProfilePirate"] = ("PirateNF", "WGAshfallReavers"),
    };

    private static readonly (string Id, int Count)[] Kit =
    {
        ("ClothingOuterHardsuitEVA", 1),
        ("ClothingHeadHelmetEVA", 1),
        ("ClothingMaskBreath", 1),
        ("OxygenTankFilled", 1),
        ("JetpackBlueFilled", 1),
        ("WeaponRifleLecter", 1),
        ("Magazine68x52mmCaseless", 4),
        ("BreachingCharge", 2),
        ("CrowbarRed", 1),
        ("ShipRepairDevice", 1),
        ("MedkitCombatFilled", 1),
        ("WGHackDart", 2),
    };

    public override string Command => "numobcrew";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length == 0 || !Subcommands.Contains(args[0]))
        {
            shell.WriteLine(Help);
            return;
        }

        if (args[0] == "clear")
        {
            Clear(shell);
            return;
        }

        if (shell.Player?.AttachedEntity is not { Valid: true } admin
            || EntityManager.GetComponent<TransformComponent>(admin).MapID is var map && map == MapId.Nullspace)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        if (args[0] == "drain")
        {
            Drain(shell, admin, args.ElementAtOrDefault(1));
            return;
        }

        var vessels = new List<VesselPrototype>();
        var profiles = new List<string>();
        var rule = WGCrewSecurityResponse.Hostile;
        int? count = null;
        foreach (var arg in args.Skip(1))
        {
            if (args[0] == "brawl" && int.TryParse(arg, out var number) && number > 1)
                count = Math.Min(number, BrawlMax);
            else if (Enum.TryParse<WGCrewSecurityResponse>(arg, true, out var parsed))
                rule = parsed;
            else if (_proto.TryIndex<VesselPrototype>(arg, out var vessel) && !vessel.Abstract)
                vessels.Add(vessel);
            else if (_proto.HasIndex<WGCrewProfilePrototype>(arg))
                profiles.Add(arg);
            else
            {
                shell.WriteError(Loc.GetString("cmd-numobcrew-bad-arg", ("arg", arg)));
                return;
            }
        }

        var fallback = _proto.Index<VesselPrototype>(DefaultVessel);
        var origin = _transform.GetWorldPosition(admin);
        if (args[0] == "board")
            Board(shell, admin, map, origin, vessels, profiles, rule, fallback);
        else if (args[0] == "brawl")
            Brawl(shell, admin, map, origin, count ?? BrawlCount, vessels, profiles);
        else if (args[0] == "ship")
            Ship(shell, admin, map, origin, vessels.ElementAtOrDefault(0) ?? fallback, profiles.ElementAtOrDefault(0) ?? BoardProfile);
        else
            Fight(shell, admin, map, origin, vessels, profiles, fallback);
    }

    /// <summary>
    /// Several crewed ships in a ring round the admin, the sides taking turns round it, each sent at the nearest ship of
    /// another side. Each ship is its own crew; the ships of one side share a battlegroup.
    /// </summary>
    private void Brawl(IConsoleShell shell, EntityUid admin, MapId map, Vector2 origin, int count,
        List<VesselPrototype> vessels, List<string> profiles)
    {
        if (vessels.Count == 0)
        {
            foreach (var id in BrawlVessels)
            {
                if (_proto.TryIndex<VesselPrototype>(id, out var vessel) && !vessel.Abstract)
                    vessels.Add(vessel);
            }
        }

        if (vessels.Count == 0)
            vessels.Add(_proto.Index<VesselPrototype>(DefaultVessel));
        if (profiles.Count == 0)
            profiles.AddRange(BrawlProfiles);

        var radius = MathF.Max(BrawlMinRadius, count * BrawlSpacing / MathF.Tau);
        var ships = new List<(EntityUid Grid, string Group, string Side, Vector2 At)>();
        for (var i = 0; i < count; i++)
        {
            var side = profiles[i % profiles.Count];
            var mission = Mission($"brawl{i}", side);
            mission.Battlegroup = $"{GroupPrefix}-{side}";
            var angle = MathF.Tau * i / count;
            var at = FreeSpot(map, origin, new Vector2(MathF.Cos(angle), MathF.Sin(angle)), radius);
            if (SpawnCrewed(shell, admin, map, at, vessels[i % vessels.Count], mission, BrawlDeckhands) is { } grid)
                ships.Add((grid, mission.Group, side, at));
        }

        foreach (var ship in ships)
        {
            EntityUid? target = null;
            var nearest = float.MaxValue;
            foreach (var other in ships)
            {
                var distance = (other.At - ship.At).LengthSquared();
                if (other.Side == ship.Side || distance >= nearest)
                    continue;

                nearest = distance;
                target = other.Grid;
            }

            if (target is not { } foe)
                continue;

            _objectives.SetQueue(ship.Grid, ship.Group, new List<WGCrewObjective>
            {
                new() { Kind = WGCrewObjectiveKind.Attack, Target = EntityManager.GetNetEntity(foe) },
            });
        }

        shell.WriteLine(Loc.GetString("cmd-numobcrew-brawl-done", ("count", ships.Count), ("radius", (int) radius)));
    }

    /// <summary>
    /// The first point out along a ring spoke whose ship-sized box holds no grid, so a brawl ship never spawns over a
    /// station, debris or another brawl ship.
    /// </summary>
    private Vector2 FreeSpot(MapId map, Vector2 origin, Vector2 direction, float radius)
    {
        var at = origin + direction * radius;
        for (var step = 0; step < BrawlFreeSteps; step++)
        {
            _grids.Clear();
            _map.FindGridsIntersecting(map, Box2.CenteredAround(at, new Vector2(BrawlSpacing)), ref _grids,
                approx: true, includeMap: false);
            if (_grids.Count == 0)
                break;

            at += direction * BrawlSpacing;
        }

        return at;
    }

    /// <summary>A crewed ship holding still ahead, and a ship with a kit crate that the admin is moved onto.</summary>
    private void Board(IConsoleShell shell, EntityUid admin, MapId map, Vector2 origin, List<VesselPrototype> vessels,
        List<string> profiles, WGCrewSecurityResponse rule, VesselPrototype fallback)
    {
        var mission = Mission("board", profiles.ElementAtOrDefault(0) ?? BoardProfile);
        mission.BoardingResponse = rule;
        mission.DockingResponse = rule;
        if (SpawnCrewed(shell, admin, map, origin + BoardOffset, vessels.ElementAtOrDefault(0) ?? fallback, mission)
            is not { } target)
            return;

        _objectives.SetQueue(target, mission.Group,
            new List<WGCrewObjective> { new() { Kind = WGCrewObjectiveKind.Hold } });

        var own = vessels.ElementAtOrDefault(1) ?? fallback;
        if (!_vessels.TrySpawnVessel(own, map, origin + PlayerOffset, admin, out var ship))
        {
            shell.WriteError(Loc.GetString("cmd-numobcrew-no-ship", ("vessel", own.ID)));
            return;
        }

        EntityManager.EnsureComponent<NumobCrewTestComponent>(ship.Value);
        var spot = new EntityCoordinates(ship.Value,
            EntityManager.GetComponent<MapGridComponent>(ship.Value).LocalAABB.Center);
        var points = EntityManager.EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (points.MoveNext(out _, out var point, out var xform))
        {
            if (point.SpawnType != SpawnPointType.LateJoin || xform.GridUid != ship.Value)
                continue;

            spot = xform.Coordinates;
            break;
        }

        _transform.SetCoordinates(admin, spot);
        var missing = SpawnKit(spot);
        if (missing.Count > 0)
            shell.WriteLine(Loc.GetString("cmd-numobcrew-kit-missing", ("items", string.Join(", ", missing))));

        shell.WriteLine(Loc.GetString("cmd-numobcrew-board-done",
            ("ship", EntityManager.GetNetEntity(ship.Value)),
            ("target", EntityManager.GetNetEntity(target))));
    }

    /// <summary>One crewed ship near the admin with no orders but to hold, clear of every other grid.</summary>
    private void Ship(IConsoleShell shell, EntityUid admin, MapId map, Vector2 origin, VesselPrototype vessel, string profile)
    {
        var mission = Mission($"ship{++_ships}", profile);
        var at = FreeSpot(map, origin, Vector2.UnitY, BoardOffset.Length());
        if (SpawnCrewed(shell, admin, map, at, vessel, mission) is not { } grid)
            return;

        _objectives.SetQueue(grid, mission.Group,
            new List<WGCrewObjective> { new() { Kind = WGCrewObjectiveKind.Hold } });
    }

    /// <summary>
    /// Empties a ship's plant and batteries, to test the crew bringing her power back: the grid given, else the one
    /// the admin stands on.
    /// </summary>
    private void Drain(IConsoleShell shell, EntityUid admin, string? arg)
    {
        EntityUid? grid = EntityManager.GetComponent<TransformComponent>(admin).GridUid;
        if (arg != null)
        {
            grid = NetEntity.TryParse(arg, out var net) && EntityManager.TryGetEntity(net, out var given)
                && EntityManager.HasComponent<MapGridComponent>(given)
                ? given
                : null;
        }

        if (grid is not { } ship)
        {
            shell.WriteError(Loc.GetString("cmd-numobcrew-drain-no-grid"));
            return;
        }

        var (machines, batteries) = _work.Drain(ship);
        shell.WriteLine(Loc.GetString("cmd-numobcrew-drained",
            ("grid", EntityManager.GetNetEntity(ship)),
            ("machines", machines),
            ("batteries", batteries)));
    }

    /// <summary>Two crewed ships under different flags, each ordered to attack the other.</summary>
    private void Fight(IConsoleShell shell, EntityUid admin, MapId map, Vector2 origin, List<VesselPrototype> vessels,
        List<string> profiles, VesselPrototype fallback)
    {
        var missionA = Mission("a", profiles.ElementAtOrDefault(0) ?? FightProfileA);
        var missionB = Mission("b", profiles.ElementAtOrDefault(1) ?? FightProfileB);
        var vesselA = vessels.ElementAtOrDefault(0) ?? Default(FightVesselA, fallback);
        var vesselB = vessels.ElementAtOrDefault(1) ?? Default(FightVesselB, fallback);
        if (SpawnCrewed(shell, admin, map, origin + FightOffsetA, vesselA, missionA, FightDeckhands) is not { } a
            || SpawnCrewed(shell, admin, map, origin + FightOffsetB, vesselB, missionB, FightDeckhands) is not { } b)
            return;

        _objectives.SetQueue(a, missionA.Group, new List<WGCrewObjective>
        {
            new() { Kind = WGCrewObjectiveKind.Attack, Target = EntityManager.GetNetEntity(b) },
        });
        _objectives.SetQueue(b, missionB.Group, new List<WGCrewObjective>
        {
            new() { Kind = WGCrewObjectiveKind.Attack, Target = EntityManager.GetNetEntity(a) },
        });

        shell.WriteLine(Loc.GetString("cmd-numobcrew-fight-done",
            ("a", EntityManager.GetNetEntity(a)),
            ("b", EntityManager.GetNetEntity(b))));
    }

    private VesselPrototype Default(string id, VesselPrototype fallback)
    {
        return _proto.TryIndex<VesselPrototype>(id, out var vessel) ? vessel : fallback;
    }

    private static WGCrewMission Mission(string name, string profile)
    {
        var group = $"{GroupPrefix}-{name}";
        var mission = new WGCrewMission { Group = group, Callsign = group, Battlegroup = group, Profile = profile };
        if (Flags.TryGetValue(profile, out var flag))
        {
            mission.Faction = flag.Faction;
            mission.Company = flag.Company;
        }

        return mission;
    }

    /// <summary>Spawns a vessel and its crew, using the shared crew brain.</summary>
    private EntityUid? SpawnCrewed(IConsoleShell shell, EntityUid admin, MapId map, Vector2 position,
        VesselPrototype vessel,
        WGCrewMission mission,
        int deckhands = Deckhands)
    {
        if (!_vessels.TrySpawnVessel(vessel, map, position, admin, out var grid))
        {
            shell.WriteError(Loc.GetString("cmd-numobcrew-no-ship", ("vessel", vessel.ID)));
            return null;
        }

        EntityManager.EnsureComponent<NumobCrewTestComponent>(grid.Value);
        // The crew call the ship by its name on the radio, not by the test group.
        var name = EntityManager.GetComponent<MetaDataComponent>(grid.Value).EntityName;
        mission.Callsign = name.Length <= WGCrewLimits.MaxCallsign ? name : name[..WGCrewLimits.MaxCallsign];
        // The ship is handed over as an encounter's is: plant lit, batteries charged, fuel stowed for an engineer.
        var posts = _setup.Plan(grid.Value, deckhands, true);
        _power.SetPower(true, grid.Value, false);
        _work.Commission(grid.Value);
        if (posts.Any(post => post.Role == WGCrewRoles.Engineer.Id))
            _work.StockFuel(grid.Value);
        List<EntityUid> crew;
        if (!_setup.TrySpawn(grid.Value, posts, mission, out crew))
            shell.WriteError(Loc.GetString("cmd-numobcrew-crew-short", ("group", mission.Group)));

        shell.WriteLine(Loc.GetString("cmd-numobcrew-ship",
            ("group", mission.Group),
            ("grid", EntityManager.GetNetEntity(grid.Value)),
            ("count", crew.Count),
            ("brain", "numob")));
        return grid;
    }

    /// <summary>Spawns the boarding kit in a crate. Returns the kit items that have no prototype.</summary>
    private List<string> SpawnKit(EntityCoordinates coordinates)
    {
        var missing = new List<string>();
        var crate = EntityManager.SpawnAttachedTo(Crate, coordinates);
        foreach (var (id, count) in Kit)
        {
            if (!_proto.HasIndex<EntityPrototype>(id))
            {
                missing.Add(id);
                continue;
            }

            for (var i = 0; i < count; i++)
            {
                EntityManager.SpawnInContainerOrDrop(id, crate, CrateContainer);
            }
        }

        return missing;
    }

    /// <summary>Removes the command's crews and ships. A ship with a player aboard stays.</summary>
    private void Clear(IConsoleShell shell)
    {
        var occupied = new HashSet<EntityUid>();
        var players = EntityManager.EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid is { } on)
                occupied.Add(on);
        }

        var crews = new HashSet<(EntityUid Grid, string Group)>();
        var members = EntityManager.EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (members.MoveNext(out var uid, out var crew, out var xform))
        {
            if (crew.Group.StartsWith(GroupPrefix + "-", StringComparison.Ordinal)
                && _setup.CrewGrid(uid, crew, xform) is { } grid)
                crews.Add((grid, crew.Group));
        }

        var removed = 0;
        foreach (var (grid, group) in crews)
            removed += _setup.ClearCrew(grid, group);

        var ships = 0;
        var kept = 0;
        var marked = EntityManager.EntityQueryEnumerator<NumobCrewTestComponent>();
        while (marked.MoveNext(out var ship, out _))
        {
            if (occupied.Contains(ship))
            {
                kept++;
                continue;
            }

            EntityManager.QueueDeleteEntity(ship);
            ships++;
        }

        shell.WriteLine(Loc.GetString("cmd-numobcrew-cleared", ("crew", removed), ("ships", ships), ("kept", kept)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length == 1)
            return CompletionResult.FromHintOptions(Subcommands, Loc.GetString("cmd-numobcrew-hint-sub"));

        if (args[0] == "clear" || args[0] == "drain")
            return CompletionResult.Empty;

        var options = new List<CompletionOption>();
        if (args[0] == "board")
            options.AddRange(Enum.GetNames<WGCrewSecurityResponse>()
                .Select(name => new CompletionOption(name.ToLowerInvariant())));

        options.AddRange(CompletionHelper.PrototypeIDs<WGCrewProfilePrototype>());
        options.AddRange(CompletionHelper.PrototypeIDs<VesselPrototype>());
        return CompletionResult.FromHintOptions(options, Loc.GetString("cmd-numobcrew-hint-arg"));
    }
}
