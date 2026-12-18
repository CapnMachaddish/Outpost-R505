using Content.Server._NF.StationEvents.Components;
using Content.Server.Administration;
using Content.Server.NPC.HTN;
using Content.Server.Procedural;
using Content.Server.Shuttles.Systems;
using Content.Server.Spawners.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Administration;
using Content.Shared.Mobs.Components;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Console;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server._WG.Numob;

/// <summary>
/// Builds a bluespace dungeon on a new map, loads a vessel beside it and puts the admin aboard. With a mob family,
/// every mob of the dungeon is swapped for a random mob of that family.
/// </summary>
[AdminCommand(AdminFlags.Debug)]
public sealed class NumobDemoCommand : LocalizedEntityCommands
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DungeonSystem _dungeon = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private MobFamilySystem _family = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;

    private const string DefaultVessel = "Guppy";
    private const string DefaultEvent = "BluespaceDungeonBasalt";
    private const string EventPrefix = "BluespaceDungeon";
    private const string SpawnerPrefix = "WGNumobSpawn";
    private const float ShipGap = 30f;

    public override string Command => "numobdemo";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player?.AttachedEntity is not { } admin)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        var seed = _random.Next();
        var vesselId = DefaultVessel;
        var eventId = DefaultEvent;
        MobFamilyPrototype? family = null;
        foreach (var arg in args)
        {
            if (int.TryParse(arg, out var number))
                seed = number;
            else if (_proto.TryIndex<MobFamilyPrototype>(arg, out var found))
                family = found;
            else if (_proto.HasIndex<VesselPrototype>(arg))
                vesselId = arg;
            else if (TryGetGroup(arg, out _))
                eventId = arg;
            else
            {
                shell.WriteError(Loc.GetString("cmd-numobdemo-bad-arg", ("arg", arg)));
                return;
            }
        }

        var vessel = _proto.Index<VesselPrototype>(vesselId);
        if (!TryGetGroup(eventId, out var group) || !_proto.TryIndex(group.Protos[0], out var config))
        {
            shell.WriteError(Loc.GetString("cmd-numobdemo-bad-arg", ("arg", eventId)));
            return;
        }

        List<EntProtoId>? mobs = null;
        if (family != null)
        {
            mobs = FamilyMobs(family);
            if (mobs.Count == 0)
            {
                shell.WriteError(Loc.GetString("cmd-numobdemo-empty-family", ("family", family.ID)));
                return;
            }
        }

        var map = _map.CreateMap(out var mapId);
        EntityManager.EnsureComponent<NumobConvertMapComponent>(map);
        var grid = _map.CreateGridEntity(mapId);
        var physicsName = _factory.GetComponentName<PhysicsComponent>();
        var components = new ComponentRegistry();
        foreach (var (name, entry) in group.AddComponents)
        {
            if (name != physicsName)
                components[name] = entry;
        }

        EntityManager.AddComponents(grid, components);
        shell.WriteLine(Loc.GetString("cmd-numobdemo-start", ("seed", seed), ("map", (int) mapId)));

        try
        {
            await _dungeon.GenerateDungeonAsync(config, config.ID, grid, grid.Comp, Vector2i.Zero, seed);
        }
        catch (Exception e)
        {
            shell.WriteError(Loc.GetString("cmd-numobdemo-failed", ("error", e.ToString())));
            _map.DeleteMap(mapId);
            return;
        }

        if (!EntityManager.EntityExists(grid))
            return;

        // This runs after an await in an async void method, so an exception here must not escape.
        try
        {
            if (group.AddComponents.TryGetValue(physicsName, out var wanted)
                && wanted.Component is PhysicsComponent wantedBody
                && EntityManager.TryGetComponent<PhysicsComponent>(grid, out var body))
            {
                _physics.SetBodyType(grid, wantedBody.BodyType, body: body);
                _physics.SetBodyStatus(grid, body, wantedBody.BodyStatus);
            }

            if (family != null && mobs != null)
            {
                var swapped = SwapMobs(grid, mobs);
                shell.WriteLine(Loc.GetString("cmd-numobdemo-swapped", ("count", swapped), ("family", family.ID)));
            }

            var edge = grid.Comp.LocalAABB;
            var offset = new Vector2(edge.Center.X, edge.Bottom - ShipGap);
            if (!_loader.TryLoadGrid(mapId, vessel.ShuttlePath, out var ship, offset: offset))
            {
                shell.WriteError(Loc.GetString("cmd-numobdemo-no-ship", ("vessel", vesselId)));
                _map.DeleteMap(mapId);
                return;
            }

            _shuttle.AddIFFFlag(ship.Value, IFFFlags.IsPlayerShuttle);

            if (EntityManager.EntityExists(admin))
            {
                var target = new EntityCoordinates(ship.Value, ship.Value.Comp.LocalAABB.Center);
                var points = EntityManager.EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
                while (points.MoveNext(out _, out var point, out var xform))
                {
                    if (point.SpawnType != SpawnPointType.LateJoin || xform.GridUid != ship.Value.Owner)
                        continue;

                    target = xform.Coordinates;
                    break;
                }

                _transform.SetCoordinates(admin, target);
            }

            shell.WriteLine(Loc.GetString("cmd-numobdemo-done",
                ("seed", seed),
                ("map", (int) mapId),
                ("vgroid", grid.Owner.Id),
                ("ship", ship.Value.Owner.Id)));
        }
        catch (Exception e)
        {
            shell.WriteError(Loc.GetString("cmd-numobdemo-failed", ("error", e.ToString())));
            if (_map.MapExists(mapId))
                _map.DeleteMap(mapId);
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        var options = new List<CompletionOption>();
        foreach (var family in _proto.EnumeratePrototypes<MobFamilyPrototype>())
        {
            if (family.Convert)
                options.Add(new CompletionOption(family.ID));
        }

        foreach (var rule in _proto.EnumeratePrototypes<EntityPrototype>())
        {
            if (rule.ID.StartsWith(EventPrefix, StringComparison.Ordinal) && TryGetGroup(rule.ID, out _))
                options.Add(new CompletionOption(rule.ID));
        }

        options.AddRange(CompletionHelper.PrototypeIDs<VesselPrototype>());
        return CompletionResult.FromHintOptions(options, Loc.GetString("cmd-numobdemo-hint"));
    }

    /// <summary>The mobs of the arena spawner markers that belong to the family.</summary>
    private List<EntProtoId> FamilyMobs(MobFamilyPrototype family)
    {
        var mobs = new List<EntProtoId>();
        foreach (var marker in _proto.EnumeratePrototypes<EntityPrototype>())
        {
            if (!marker.ID.StartsWith(SpawnerPrefix, StringComparison.Ordinal)
                || !marker.TryGetComponent<ConditionalSpawnerComponent>(out var spawner, _factory))
                continue;

            foreach (var id in spawner.Prototypes)
            {
                if (!mobs.Contains(id) && _proto.TryIndex(id, out var mob) && _family.FindForPrototype(mob) == family)
                    mobs.Add(id);
            }
        }

        return mobs;
    }

    /// <summary>Whether the mob's family keeps it out of the demo's swap (<see cref="MobFamilyPrototype.DemoKeep"/>).</summary>
    private bool DemoKeeps(EntityUid uid)
    {
        return EntityManager.TryGetComponent<NumobComponent>(uid, out var ai)
            && ai.ActiveFamily is { } family
            && _proto.TryIndex(family, out var proto)
            && proto.DemoKeep;
    }

    /// <summary>Swaps each NPC mob on the grid, not turrets or mobs another module hosts, for a random one from the list.</summary>
    private int SwapMobs(EntityUid grid, List<EntProtoId> mobs)
    {
        var spots = new List<(EntityUid Uid, EntityCoordinates Coordinates)>();
        var query = EntityManager.EntityQueryEnumerator<HTNComponent, MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.GridUid == grid && !DemoKeeps(uid))
                spots.Add((uid, xform.Coordinates));
        }

        foreach (var (uid, coordinates) in spots)
        {
            EntityManager.QueueDeleteEntity(uid);
            EntityManager.SpawnAtPosition(_random.Pick(mobs), coordinates);
        }

        return spots.Count;
    }

    /// <summary>Finds the first dungeon spawn group with prototypes in a bluespace error event.</summary>
    private bool TryGetGroup(string eventId, [NotNullWhen(true)] out BluespaceDungeonSpawnGroup? group)
    {
        group = null;
        if (!_proto.TryIndex<EntityPrototype>(eventId, out var rule)
            || !rule.TryGetComponent<BluespaceErrorRuleComponent>(out var error, _factory))
            return false;

        foreach (var candidate in error.Groups.Values)
        {
            if (candidate is not BluespaceDungeonSpawnGroup { Protos.Count: > 0 } dungeon)
                continue;

            group = dungeon;
            return true;
        }

        return false;
    }
}
