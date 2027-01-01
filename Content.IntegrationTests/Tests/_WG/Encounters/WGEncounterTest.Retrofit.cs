#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._Mono.FireControl;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Components;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._Mono.ShipGuns;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Decals;
using Content.Shared.Maps;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Encounters;

public sealed partial class WGEncounterTest
{
    private static readonly ProtoId<WGEncounterPrototype> WGReaverPatrolProto = "WGReaverPatrol";
    private static readonly ProtoId<WGEncounterPrototype> WGReaverStrongholdProto = "WGReaverStronghold";
    private static readonly ProtoId<VesselPrototype> VictoriaProto = "Victoria";
    private static readonly ProtoId<WGPirateRetrofitPrototype> WGPirateRetrofitLightProto = "WGPirateRetrofitLight";

    private static readonly string[] WornTiles = { "FloorSteelDirty", "FloorSteelDamaged", "PlatingDamaged", "FloorBrokenWood" };

    /// <summary>
    /// A tier 0 Reaver patrol flies retrofitted civilian hulls: a Green crew, only light guns on its hardpoints and taken
    /// by its fire control, and worn decks. At tier 4 it flies the black-market line, ranked on the map by its tier.
    /// </summary>
    [Test]
    public async Task LowTierReaversFlyRetrofittedCivilianHulls()
    {
        EntityUid low = default, high = default;
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(WGReaverPatrolProto);
            var encounters = Server.System<WGEncounterSystem>();
            Assert.That(encounters.TrySpawn(prototype, new MapCoordinates(new Vector2(-45000, -45000), MapData.MapId), out low, pinned: true, tier: 0), Is.True);
            Assert.That(encounters.TrySpawn(prototype, new MapCoordinates(new Vector2(-48000, -48000), MapData.MapId), out high, pinned: true, tier: 4), Is.True);
        });
        // Power comes up and the fire control server takes the guns; a slow runner takes longer than a second.
        var controlled = false;
        for (var i = 0; i < 20 && !controlled; i++)
        {
            await RunTicks(60);
            await Server.WaitPost(() =>
            {
                var lead = SEntMan.GetComponent<WGEncounterComponent>(low).Ships["lead"];
                controlled = Guns(lead.Grid).All(gun => SEntMan.GetComponent<FireControllableComponent>(gun).ControllingServer != null);
            });
        }
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(WGReaverPatrolProto);
            var lowComp = SEntMan.GetComponent<WGEncounterComponent>(low);
            Assert.That(lowComp.Tier, Is.EqualTo(0));
            Assert.That(lowComp.Threat, Is.EqualTo(0), "Its rank on the map is its tier.");

            var lead = lowComp.Ships["lead"];
            var band = WGEncounterSystem.BandFor(prototype.Ships.First(ship => ship.Key == "lead"), 0)!;
            Assert.That(VesselOf(lead.Grid, band.Vessels), Is.Not.Null, "The lead flies a civilian hull of the tier 0 band.");
            Assert.That(lead.Retrofitted, Is.True);

            var guns = Guns(lead.Grid);
            Assert.That(guns.Count, Is.InRange(2, 3), "Two or three guns go on.");
            foreach (var gun in guns)
            {
                Assert.That(SEntMan.GetComponent<HardpointAnchorableOnlyComponent>(gun).CompatibleSizes, Is.LessThanOrEqualTo(weaponSizes.Light),
                    $"{SEntMan.ToPrettyString(gun)} is no bigger than light.");
                Assert.That(SEntMan.GetComponent<HardpointAnchorableOnlyComponent>(gun).anchoredTo, Is.Not.Null, "Each sits on a hardpoint.");
                Assert.That(SEntMan.GetComponent<FireControllableComponent>(gun).ControllingServer, Is.Not.Null, "And fire control takes it.");
            }

            Assert.That(WornTileCount(lead.Grid), Is.GreaterThan(0), "Its decks are worn.");
            Assert.That(Crew(lead.Group), Is.Not.Empty, "It is crewed.");
            foreach (var crewman in Crew(lead.Group))
            {
                Assert.That(SEntMan.GetComponent<WGCrewComponent>(crewman).Skill, Is.EqualTo(WGCrewSkill.Green), "Its crew are green.");
            }

            var highComp = SEntMan.GetComponent<WGEncounterComponent>(high);
            Assert.That(highComp.Threat, Is.EqualTo(4));
            var highLead = highComp.Ships["lead"];
            var original = prototype.Ships.First(ship => ship.Key == "lead").Vessels;
            Assert.That(VesselOf(highLead.Grid, original), Is.Not.Null, "At tier 4 the lead is a black-market gunship.");
            Assert.That(highLead.Retrofitted, Is.False, "Its guns are its own.");
            Assert.That(WornTileCount(highLead.Grid), Is.GreaterThan(0), "But its decks are worn as well.");

            Server.System<WGEncounterSystem>().End(low);
            Server.System<WGEncounterSystem>().End(high);
        });
        await RunTicks(10);
    }

    /// <summary>A tier 0 stronghold hub is a hull of the hub pool with exactly four light guns.</summary>
    [Test]
    public async Task LowTierStrongholdHubsCarryFourLightGuns()
    {
        EntityUid hub = default;
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(WGReaverStrongholdProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-51000, -51000), MapData.MapId), out hub, pinned: true, tier: 0), Is.True);
            var lead = SEntMan.GetComponent<WGEncounterComponent>(hub).Ships["lead"];
            var band = WGEncounterSystem.BandFor(prototype.Ships[0], 0)!;
            Assert.That(VesselOf(lead.Grid, band.Vessels), Is.Not.Null, "The hub is a hull of the pool.");
            var guns = Guns(lead.Grid);
            Assert.That(guns.Count, Is.EqualTo(4), "Every hub carries the same four guns.");
            Assert.That(guns.All(gun => SEntMan.GetComponent<HardpointAnchorableOnlyComponent>(gun).CompatibleSizes <= weaponSizes.Light), Is.True);
            Server.System<WGEncounterSystem>().End(hub);
        });
        await RunTicks(10);
    }

    [TestPrototypes]
    private const string UsspHubPrototypes = @"
- type: wgEncounter
  id: WGTestUsspHubLedokol
  name: wg-reaver-name-stronghold
  start: Manual
  lifetime: Persistent
  ships:
  - key: lead
    vessel: Ledokol
    retrofit: WGPirateRetrofitHubLight
    deckhands: 0
    captain: false
    roles: [ WGCrewPilot ]

- type: wgEncounter
  id: WGTestUsspHubBuran
  name: wg-reaver-name-stronghold
  start: Manual
  lifetime: Persistent
  ships:
  - key: lead
    vessel: Buran
    retrofit: WGPirateRetrofitHubHeavy
    deckhands: 0
    captain: false
    roles: [ WGCrewPilot ]

- type: wgEncounter
  id: WGTestUsspHubLedokolHeavy
  name: wg-reaver-name-stronghold
  start: Manual
  lifetime: Persistent
  ships:
  - key: lead
    vessel: Ledokol
    retrofit: WGPirateRetrofitHubHeavy
    deckhands: 0
    captain: false
    roles: [ WGCrewPilot ]

- type: wgEncounter
  id: WGTestUsspHubLedokolSiege
  name: wg-reaver-name-stronghold
  start: Manual
  lifetime: Persistent
  ships:
  - key: lead
    vessel: Ledokol
    retrofit: WGPirateRetrofitHubSiege
    deckhands: 0
    captain: false
    roles: [ WGCrewPilot ]

- type: wgEncounter
  id: WGTestUsspHubBuranSiege
  name: wg-reaver-name-stronghold
  start: Manual
  lifetime: Persistent
  ships:
  - key: lead
    vessel: Buran
    retrofit: WGPirateRetrofitHubSiege
    deckhands: 0
    captain: false
    roles: [ WGCrewPilot ]
";

    /// <summary>The USSP hub hulls take the hub refit's fixed gun count and carry docking ports for reinforcements.</summary>
    [TestCase("WGTestUsspHubLedokol", 4)]
    [TestCase("WGTestUsspHubBuran", 6)]
    [TestCase("WGTestUsspHubLedokolHeavy", 6)]
    [TestCase("WGTestUsspHubLedokolSiege", 6)]
    [TestCase("WGTestUsspHubBuranSiege", 6)]
    public async Task UsspHubsTakeTheHubRefit(string id, int guns)
    {
        EntityUid hub = default;
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(id);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-54000, -54000), MapData.MapId), out hub, pinned: true), Is.True);
            var grid = SEntMan.GetComponent<WGEncounterComponent>(hub).Ships["lead"].Grid;
            Assert.That(Guns(grid), Has.Count.EqualTo(guns), "The refit sets the gun count, whatever the hull was mapped with.");

            var ports = 0;
            var query = SEntMan.EntityQueryEnumerator<Content.Server.Shuttles.Components.DockingComponent, TransformComponent>();
            while (query.MoveNext(out _, out _, out var xform))
            {
                if (xform.GridUid == grid)
                    ports++;
            }

            Assert.That(ports, Is.GreaterThanOrEqualTo(4), "Room for reinforcements to dock.");
            Server.System<WGEncounterSystem>().End(hub);
        });
        await RunTicks(10);
    }

    /// <summary>
    /// A hull saved with an empty fire control server still has its retrofitted guns taken at once, rather than once the
    /// server's battery has charged off the ship's power.
    /// </summary>
    [Test]
    public async Task RetrofitTakesGunsOnAHullSavedWithAnEmptyServer()
    {
        var prototypes = Server.ResolveDependency<IPrototypeManager>();
        EntityUid grid = default;
        await Server.WaitAssertion(() =>
        {
            var patrol = prototypes.Index<WGEncounterPrototype>(WGReaverPatrolProto);
            var band = WGEncounterSystem.BandFor(patrol.Ships.First(ship => ship.Key == "lead"), 0)!;
            Assert.That(band.Retrofit, Is.Not.Null);
            var path = prototypes.Index<VesselPrototype>(VictoriaProto).ShuttlePath;
            Assert.That(SEntMan.System<MapLoaderSystem>().TryLoadGrid(MapData.MapId, path, out var loaded,
                offset: new Vector2(-60000, -60000)), Is.True);
            grid = loaded!.Value.Owner;
            Server.System<WGPirateRetrofitSystem>().Apply(grid, prototypes.Index(band.Retrofit!.Value), 1);
        });
        // The power net updates receivers every half second, and a slow runner can take a few intervals.
        var controlled = false;
        for (var i = 0; i < 20 && !controlled; i++)
        {
            await RunTicks(20);
            await Server.WaitPost(() => controlled = Guns(grid).Count > 0
                && Guns(grid).All(gun => SEntMan.GetComponent<FireControllableComponent>(gun).ControllingServer != null));
        }
        await Server.WaitAssertion(() =>
        {
            var guns = Guns(grid);
            Assert.That(guns, Is.Not.Empty);
            foreach (var gun in guns)
            {
                Assert.That(SEntMan.GetComponent<FireControllableComponent>(gun).ControllingServer, Is.Not.Null,
                    $"{SEntMan.ToPrettyString(gun)} was left to an uncharged server.");
            }

            SEntMan.DeleteEntity(grid);
        });
        await RunTicks(5);
    }

    /// <summary>A retrofit cut up over many ticks leaves the hull just as one run in one go with the same seed.</summary>
    [Test]
    public async Task SteppedRetrofitMatchesOneGo()
    {
        var prototypes = Server.ResolveDependency<IPrototypeManager>();
        var retrofit = prototypes.Index<WGPirateRetrofitPrototype>(WGPirateRetrofitLightProto);
        var path = prototypes.Index<VesselPrototype>(VictoriaProto).ShuttlePath;
        var system = Server.System<WGPirateRetrofitSystem>();
        EntityUid whole = default, stepped = default;
        WGPirateRetrofitRun run = default!;
        await Server.WaitAssertion(() =>
        {
            var loader = SEntMan.System<MapLoaderSystem>();
            Assert.That(loader.TryLoadGrid(MapData.MapId, path, out var a, offset: new Vector2(-57000, -57000)), Is.True);
            Assert.That(loader.TryLoadGrid(MapData.MapId, path, out var b, offset: new Vector2(-57000, -56000)), Is.True);
            whole = a!.Value.Owner;
            stepped = b!.Value.Owner;
            system.Apply(whole, retrofit, 7);
            run = system.Begin(7);
        });

        var steps = 0;
        var done = false;
        while (!done)
        {
            await Server.WaitPost(() => done = system.Step(stepped, retrofit, run, TimeSpan.Zero));
            await RunTicks(1);
            steps++;
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(steps, Is.GreaterThan(WGPirateRetrofitRun.Steps), "The rust and grime should be cut up too.");
            Assert.That(Signature(stepped, retrofit), Is.EqualTo(Signature(whole, retrofit)), "The stepped retrofit came out different.");
            SEntMan.DeleteEntity(whole);
            SEntMan.DeleteEntity(stepped);
        });
        await RunTicks(5);
    }

    /// <summary>
    /// What a hull is made of: its tiles, its decals and the prototypes anchored or standing on it, counted. Loose litter
    /// is left out, since it can be knocked about or eaten by a machine between ticks, and so are sounds playing just then.
    /// </summary>
    private List<string> Signature(EntityUid grid, WGPirateRetrofitPrototype retrofit)
    {
        var parts = new List<string>();
        var gridComp = SEntMan.GetComponent<MapGridComponent>(grid);
        var tiles = SEntMan.System<SharedMapSystem>().GetAllTiles(grid, gridComp);
        while (tiles.MoveNext(out var tile))
        {
            parts.Add($"tile {tile.Value.GridIndices} {tile.Value.Tile.TypeId}");
        }

        var children = SEntMan.GetComponent<TransformComponent>(grid).ChildEnumerator;
        var protos = new Dictionary<string, int>();
        while (children.MoveNext(out var child))
        {
            var id = SEntMan.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID ?? "?";
            if (retrofit.Litter.Contains(id) || SEntMan.HasComponent<AudioComponent>(child))
                continue;

            protos[id] = protos.GetValueOrDefault(id) + 1;
        }

        parts.AddRange(protos.Select(p => $"{p.Key} x{p.Value}"));
        var decals = SEntMan.GetComponent<DecalGridComponent>(grid).ChunkCollection.ChunkCollection.Values;
        parts.AddRange(decals.SelectMany(chunk => chunk.Decals.Values).Select(decal => $"decal {decal.Id} {decal.Coordinates}"));
        parts.Sort(string.CompareOrdinal);
        return parts;
    }

    /// <summary>The vessel of a list whose name the grid carries, or none.</summary>
    private string? VesselOf(EntityUid grid, List<ProtoId<VesselPrototype>> vessels)
    {
        var prototypes = Server.ResolveDependency<IPrototypeManager>();
        var name = SEntMan.GetComponent<MetaDataComponent>(grid).EntityName;
        return vessels.Select(id => prototypes.Index(id)).FirstOrDefault(vessel => name.StartsWith(vessel.Name + " "))?.ID;
    }

    /// <summary>The ship guns anchored on a grid.</summary>
    private List<EntityUid> Guns(EntityUid grid)
    {
        var guns = new List<EntityUid>();
        var query = SEntMan.EntityQueryEnumerator<HardpointAnchorableOnlyComponent, ShipGunClassComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.GridUid == grid && xform.Anchored)
                guns.Add(uid);
        }

        return guns;
    }

    private int WornTileCount(EntityUid grid)
    {
        var tileDefs = Server.ResolveDependency<ITileDefinitionManager>();
        var map = Server.System<SharedMapSystem>();
        var comp = SEntMan.GetComponent<MapGridComponent>(grid);
        var count = 0;
        var tiles = map.GetAllTiles(grid, comp);
        while (tiles.MoveNext(out var tile))
        {
            if (WornTiles.Contains(tileDefs[tile.Value.Tile.TypeId].ID))
                count++;
        }

        return count;
    }

    private List<EntityUid> Crew(string group)
    {
        var crew = new List<EntityUid>();
        var query = SEntMan.EntityQueryEnumerator<WGCrewComponent>();
        while (query.MoveNext(out var uid, out var member))
        {
            if (member.Group == group)
                crew.Add(uid);
        }

        return crew;
    }
}
