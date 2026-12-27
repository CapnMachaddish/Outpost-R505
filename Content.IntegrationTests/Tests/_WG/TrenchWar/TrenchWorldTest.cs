using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Bounds;
using Content.Server._WG.Planets.Hop;
using Content.Server._WG.TrenchWar;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.PlanetNatives;
using Content.Shared._WG.Planets;
using Content.Shared._WG.TrenchWar;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.TrenchWar;

/// <summary>Vallum: its trenches, its rain, its shield and its war.</summary>
[TestFixture]
public sealed class TrenchWorldTest
{
    private const string Surface = "WGSurfaceVallum";
    private const int Radius = 112;

    /// <summary>Builds Vallum's layers and lays its trenches, as the preload would before the ground forms.</summary>
    private static async Task<(EntityUid Network, EntityUid Ground, EntityUid Orbit, List<EntityUid> Layers)> Build(TestPair pair, int? seed = null)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        await PlanetFixture.EnableFeature(pair);
        var holds = new List<Task>();
        EntityUid network = default, ground = default, orbit = default;
        var layers = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PlanetCVars.Bounds, true);
            server.CfgMan.SetCVar(PlanetCVars.Radius, Radius);
            var built = server.System<WGPlanetNetworkSystem>().BuildNetwork(proto.Index<WGPlanetSurfacePrototype>(Surface), Vector2.Zero, Surface, null);
            Assert.That(built, Is.Not.Null);
            network = built!.Value;
            var comp = entMan.GetComponent<WGPlanetNetworkComponent>(network);
            layers.AddRange(comp.Layers);
            ground = comp.GroundMap;
            orbit = comp.OrbitMap;
            Assert.That(entMan.HasComponent<WGTrenchWorldComponent>(ground), Is.True, "Vallum's ground is not marked a trench world.");
            if (seed != null)
                entMan.GetComponent<WGTrenchWorldComponent>(ground).Seed = seed;

            var starting = new WGPlanetPreloadStartingEvent(ground, Vector2.Zero, Radius, holds);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref starting);
        });

        for (var attempt = 0; attempt < 900 && holds.Any(hold => !hold.IsCompleted); attempt++)
            await pair.RunTicksSync(10);

        Assert.That(holds.All(hold => hold.IsCompletedSuccessfully), Is.True, "The trenches were not laid.");
        return (network, ground, orbit, layers);
    }

    /// <summary>
    /// The plan's tiles are on the ground, the biome grows banks and sandbags on them, it rains, and nothing on the
    /// orbit layer may hop away.
    /// </summary>
    [Test]
    public async Task TrenchesRainAndShield()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (network, ground, orbit, layers) = await Build(pair);

        try
        {
            WGTrenchPost step = default;
            Vector2i bank = default;
            EntityUid standing = default;
            await server.WaitAssertion(() =>
            {
                var front = entMan.GetComponent<WGTrenchFrontComponent>(ground);
                var grid = entMan.GetComponent<MapGridComponent>(ground);
                var maps = entMan.System<SharedMapSystem>();
                var tiles = server.ResolveDependency<ITileDefinitionManager>();
                Assert.That(front.Laid, Is.True);
                Assert.That(front.Plan.Sides[0].FireSteps, Is.Not.Empty);

                string TileAt(Vector2i cell) => tiles[maps.GetTileRef(ground, grid, front.Origin + cell).Tile.TypeId].ID;

                // A fire step well inside the world, so nothing clipped it.
                step = front.Plan.Sides[0].FireSteps.OrderBy(post => post.Tile.LengthSquared).First();
                Assert.That(TileAt(step.Tile), Is.EqualTo(WGTrenchWorldSystem.FloorTile));
                Assert.That(TileAt(step.Tile + step.Facing), Is.EqualTo(WGTrenchWorldSystem.BagsTile));
                bank = front.Plan.Cells.Where(pair => pair.Value == WGTrenchCell.Bank)
                    .OrderBy(pair => (pair.Key - step.Tile).LengthSquared).First().Key;
                Assert.That(TileAt(bank), Is.EqualTo(WGTrenchWorldSystem.BankTile));
            });

            // Someone standing there brings the ground in round them, and its earthworks with it.
            var world = entMan.System<WGTrenchWorldSystem>();
            var at = Vector2.Zero;
            await server.WaitPost(() => at = world.Coordinates(ground, entMan.GetComponent<WGTrenchFrontComponent>(ground), step.Tile).Position);
            await PlanetFixture.AttachViewer(pair, ground, at);
            await pair.RunSeconds(4f);

            await server.WaitAssertion(() =>
            {
                var front = entMan.GetComponent<WGTrenchFrontComponent>(ground);
                var grid = entMan.GetComponent<MapGridComponent>(ground);
                var maps = entMan.System<SharedMapSystem>();

                bool Grown(Vector2i cell, string prototype) => maps.GetAnchoredEntities(ground, grid, front.Origin + cell)
                    .Any(uid => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == prototype);

                Assert.That(Grown(step.Tile + step.Facing, "WGTrenchSandbags"), Is.True, "No sandbags grew before the fire step.");
                Assert.That(Grown(bank, "WGTrenchBank"), Is.True, "No bank grew on a bank tile.");
                Assert.That(maps.GetAnchoredEntities(ground, grid, front.Origin + step.Tile).Any(), Is.False, "Something grew in the trench.");

                // It rains, though the weather cycle is switched off.
                Assert.That(server.CfgMan.GetCVar(PlanetCVars.PlanetWeather), Is.False);
                var weather = entMan.GetComponent<WGPlanetWeatherComponent>(network);
                Assert.That(weather.Current, Is.Not.Null, "It is not raining on Vallum.");

                // The shield: a hull on the orbit layer may not hop out; one on the ground is nobody's business.
                Assert.That(entMan.HasComponent<WGPlanetShieldComponent>(orbit), Is.True);
                var held = entMan.SpawnAttachedTo(WGSquadSystem.SquadPrototype, new EntityCoordinates(orbit, Vector2.Zero));
                var leaving = new WGPlanetHopAttemptEvent(held, false, string.Empty);
                entMan.EventBus.RaiseEvent(EventSource.Local, ref leaving);
                Assert.That(leaving.Cancelled, Is.True, "The shield let a hull hop out of orbit.");
                Assert.That(leaving.Reason, Is.Not.Empty);

                var below = entMan.SpawnAttachedTo(WGSquadSystem.SquadPrototype, new EntityCoordinates(ground, Vector2.Zero));
                var landed = new WGPlanetHopAttemptEvent(below, false, string.Empty);
                entMan.EventBus.RaiseEvent(EventSource.Local, ref landed);
                Assert.That(landed.Cancelled, Is.False);
                // Going in: the first order warns everyone aboard and is refused, and she stands off.
                var entering = new WGOrbitEntryAttemptEvent(below, orbit, held, false, string.Empty);
                entMan.EventBus.RaiseEvent(EventSource.Local, ref entering);
                Assert.That(entering.Cancelled, Is.True, "A hull went under the shield without a warning.");
                Assert.That(entering.Reason, Is.Not.Empty);
                var again = new WGOrbitEntryAttemptEvent(below, orbit, held, false, string.Empty);
                entMan.EventBus.RaiseEvent(EventSource.Local, ref again);
                Assert.That(again.Cancelled, Is.True, "The stand-off did not hold.");
                standing = below;
                entMan.DeleteEntity(held);
            });

            // Once she has stood off, the same order takes her in.
            await pair.RunSeconds((float) WGPlanetShieldSystem.StandOff.TotalSeconds + 1f);
            await server.WaitAssertion(() =>
            {
                var after = new WGOrbitEntryAttemptEvent(standing, orbit, standing, false, string.Empty);
                entMan.EventBus.RaiseEvent(EventSource.Local, ref after);
                Assert.That(after.Cancelled, Is.False, "The order given again after the stand-off was refused.");
                entMan.DeleteEntity(standing);
            });
        }
        finally
        {
            await PlanetFixture.Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// With someone on the ground both armies bring up opposing squads out of sight and send them to their fire steps.
    /// </summary>
    [Test]
    public async Task TheWarComesToWhoeverIsThere()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (_, ground, _, layers) = await Build(pair);

        try
        {
            var at = Vector2.Zero;
            await server.WaitPost(() =>
            {
                var front = entMan.GetComponent<WGTrenchFrontComponent>(ground);
                // In the middle of no-man's-land, between the two.
                var middle = front.Plan.Front.OrderBy(cell => cell.LengthSquared).First();
                at = entMan.System<WGTrenchWorldSystem>().Coordinates(ground, front, middle).Position;
                // The war waits for the ground to be whole; the test lays no more than the trenches.
                entMan.EnsureComponent<WGPlanetPreloadedComponent>(ground);
            });

            var viewer = await PlanetFixture.AttachViewer(pair, ground, at);
            // Nobody shoots the onlooker: the test is about the armies.
            await server.WaitPost(() => entMan.EnsureComponent<GodmodeComponent>(viewer));
            await pair.RunSeconds(75f);

            await server.WaitAssertion(() =>
            {
                var war = entMan.GetComponent<WGTrenchWarComponent>(ground);
                var squads = entMan.System<WGSquadSystem>();
                var director = entMan.System<WGTrenchWarSystem>();
                Assert.That(war.Begun, Is.True);
                var factions = new HashSet<string>[] { new(), new() };
                for (var side = 0; side < 2; side++)
                {
                    Assert.That(director.SquadsOf(war, side), Is.GreaterThanOrEqualTo(1), $"Side {side} has nobody in the field.");
                    foreach (var entry in war.Squads.Where(squad => squad.Side == side))
                    {
                        var squad = entMan.GetComponent<WGSquadComponent>(entry.Squad);
                        Assert.That(squad.Members, Is.Not.Empty);
                        foreach (var uid in squad.Members)
                        {
                            Assert.That(entMan.HasComponent<WGCrewComponent>(uid), Is.True);
                            Assert.That(entMan.HasComponent<WGPlanetNativeComponent>(uid), Is.False, "A soldier is under the planet's truce.");
                            factions[side].UnionWith(entMan.GetComponent<NpcFactionMemberComponent>(uid).Factions.Select(f => f.Id));
                        }
                    }
                }

                TestContext.Out.WriteLine($"squads: {war.Squads.Count}; side 0 {string.Join(",", factions[0])}; side 1 {string.Join(",", factions[1])}");
                Assert.That(factions[0], Is.Not.Empty);
                Assert.That(factions[0].Overlaps(factions[1]), Is.False, "Both sides are the same army.");
            });
        }
        finally
        {
            await PlanetFixture.Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Two squads of the two armies set down in sight of each other fight, and say so.</summary>
    [Test]
    public async Task SquadsFightEachOther()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (_, ground, _, layers) = await Build(pair);

        try
        {
            var at = Vector2.Zero;
            var men = new List<EntityUid>();
            await server.WaitPost(() =>
            {
                var front = entMan.GetComponent<WGTrenchFrontComponent>(ground);
                var middle = front.Plan.Front.OrderBy(cell => cell.LengthSquared).First();
                at = entMan.System<WGTrenchWorldSystem>().Coordinates(ground, front, middle).Position;
            });

            var viewer = await PlanetFixture.AttachViewer(pair, ground, at + new Vector2(0f, 3f));
            await server.WaitPost(() => entMan.EnsureComponent<GodmodeComponent>(viewer));
            await pair.RunSeconds(3f);

            await server.WaitPost(() =>
            {
                var war = entMan.GetComponent<WGTrenchWarComponent>(ground);
                var front = entMan.GetComponent<WGTrenchFrontComponent>(ground);
                var director = entMan.System<WGTrenchWarSystem>();
                var squads = entMan.System<WGSquadSystem>();
                for (var side = 0; side < 2; side++)
                {
                    var squad = squads.Form(ground, war.Armies[side].Voice);
                    for (var i = 0; i < 4; i++)
                    {
                        var cell = entMan.System<WGTrenchWorldSystem>().CellOf(front, at + new Vector2(side == 0 ? -4f : 4f, i - 1.5f));
                        var man = director.Field(ground, front, war.Armies[side], cell, i == 0);
                        Assert.That(man, Is.Not.Null);
                        squads.Join(squad, man!.Value);
                        men.Add(man.Value);
                    }
                }
            });

            await pair.RunSeconds(25f);

            await server.WaitAssertion(() =>
            {
                var mobs = entMan.System<MobStateSystem>();
                var hurt = men.Count(uid => !entMan.EntityExists(uid) || !mobs.IsAlive(uid)
                    || entMan.GetComponent<DamageableComponent>(uid).TotalDamage > 0);
                Assert.That(hurt, Is.GreaterThan(0), "Eight men of two armies stood eight tiles apart for 25 seconds and nobody was hurt.");
            });
        }
        finally
        {
            await PlanetFixture.Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A dead soldier near someone sinks into the mud after a while with his kit; one nobody is near is gone at once.
    /// </summary>
    [Test]
    public async Task TheMudTakesTheFallen()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (_, ground, _, layers) = await Build(pair);

        try
        {
            var at = Vector2.Zero;
            await server.WaitPost(() =>
            {
                var front = entMan.GetComponent<WGTrenchFrontComponent>(ground);
                var middle = front.Plan.Front.OrderBy(cell => cell.LengthSquared).First();
                at = entMan.System<WGTrenchWorldSystem>().Coordinates(ground, front, middle).Position;
                entMan.EnsureComponent<WGPlanetPreloadedComponent>(ground);
                var war = entMan.GetComponent<WGTrenchWarComponent>(ground);
                war.SinkAfter = 3f;
                war.SinkTime = 3f;
                // The test is about the dead: no one else comes up.
                war.SquadsPerSide = 0;
            });

            var viewer = await PlanetFixture.AttachViewer(pair, ground, at);
            await server.WaitPost(() => entMan.EnsureComponent<GodmodeComponent>(viewer));
            await pair.RunSeconds(3f);

            EntityUid near = default, far = default, dropped = default, worn = default;
            await server.WaitPost(() =>
            {
                var war = entMan.GetComponent<WGTrenchWarComponent>(ground);
                var front = entMan.GetComponent<WGTrenchFrontComponent>(ground);
                var director = entMan.System<WGTrenchWarSystem>();
                var world = entMan.System<WGTrenchWorldSystem>();
                var mobs = entMan.System<MobStateSystem>();
                Assert.That(war.Begun, Is.True);

                near = director.Field(ground, front, war.Armies[0], world.CellOf(front, at + new Vector2(5f, 0f)), false)!.Value;
                far = director.Field(ground, front, war.Armies[1], world.CellOf(front, at + new Vector2(war.Forget + 12f, 0f)), false)!.Value;
                var kit = entMan.GetComponent<WGTrenchSoldierComponent>(near).Kit;
                Assert.That(kit, Has.Count.GreaterThanOrEqualTo(2), "A soldier was issued nothing.");
                dropped = kit[0];
                worn = kit[1];
                Assert.That(entMan.System<SharedContainerSystem>().TryRemoveFromContainer(dropped, true), Is.True);
                Assert.That(entMan.GetComponent<TransformComponent>(dropped).ParentUid, Is.EqualTo(ground));
                mobs.ChangeMobState(near, MobState.Dead);
                mobs.ChangeMobState(far, MobState.Dead);
            });

            await pair.RunSeconds(7f);
            await server.WaitAssertion(() =>
            {
                var director = entMan.System<WGTrenchWarSystem>();
                Assert.That(entMan.EntityExists(far), Is.False, "A man who died far from everyone was left lying.");
                Assert.That(entMan.EntityExists(near), Is.True, "The mud took a man the moment he fell.");
                Assert.That(director.IsSinking(near), Is.True, "A man three seconds dead is not sinking.");
                Assert.That(director.IsSinking(dropped), Is.True, "The kit beside him is not sinking with him.");
                Assert.That(director.IsSinking(worn), Is.False);
            });

            await pair.RunSeconds(5f);
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.EntityExists(near), Is.False, "The mud never closed over him.");
                Assert.That(entMan.EntityExists(dropped), Is.False, "His kit was left on the mud.");
                Assert.That(entMan.EntityExists(worn), Is.False);
            });
        }
        finally
        {
            await PlanetFixture.Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A place is in sight when a player is close to it or has it in view with nothing solid between.
    /// </summary>
    [Test]
    public async Task SightIsNearOrSeen()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (_, ground, _, layers) = await Build(pair);

        try
        {
            var at = Vector2.Zero;
            await server.WaitPost(() =>
            {
                var front = entMan.GetComponent<WGTrenchFrontComponent>(ground);
                var middle = front.Plan.Front.OrderBy(cell => cell.LengthSquared).First();
                at = entMan.System<WGTrenchWorldSystem>().Coordinates(ground, front, middle).Position;
            });

            var viewer = await PlanetFixture.AttachViewer(pair, ground, at);
            await server.WaitPost(() => entMan.EnsureComponent<GodmodeComponent>(viewer));
            await pair.RunSeconds(4f);

            await server.WaitAssertion(() =>
            {
                var war = entMan.GetComponent<WGTrenchWarComponent>(ground);
                var director = entMan.System<WGTrenchWarSystem>();
                Assert.That(war.Near, Is.LessThan(war.View));
                var between = (war.Near + war.View) / 2f;

                Assert.That(director.InSight(ground, at + new Vector2(war.Near - 2f, 0f)), Is.True, "A place close by is not in sight.");
                Assert.That(director.InSight(ground, at + new Vector2(war.View + 6f, 0f)), Is.False, "A place past the view is in sight.");

                // Some way out of no-man's-land is open: look along it, then stand a wall in the way.
                Vector2? open = null;
                for (var i = 0; i < 16 && open == null; i++)
                {
                    var way = new Angle(i * MathF.Tau / 16f).ToVec();
                    if (director.InSight(ground, at + way * between))
                        open = way;
                }

                Assert.That(open, Is.Not.Null, "Nothing can be seen from the middle of no-man's-land.");
                var across = new Vector2(-open!.Value.Y, open.Value.X);
                for (var i = -2; i <= 2; i++)
                {
                    entMan.SpawnAttachedTo("WGTrenchBank", new EntityCoordinates(ground, at + open.Value * (between / 2f) + across * i));
                }

                Assert.That(director.InSight(ground, at + open.Value * between), Is.False, "A place behind a bank is in sight.");
            });
        }
        finally
        {
            await PlanetFixture.Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A brassard puts its wearer in its army and takes them out again; a field telephone pays out a survey logger and
    /// empties it.
    /// </summary>
    [Test]
    public async Task ABrassardTakesASideAndATelephoneSellsASurvey()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var factions = entMan.System<Content.Shared.NPC.Systems.NpcFactionSystem>();
            var inventory = entMan.System<Content.Shared.Inventory.InventorySystem>();
            var at = map.GridCoords;
            var wearer = entMan.SpawnAttachedTo("MobHuman", at);
            var member = entMan.EnsureComponent<NpcFactionMemberComponent>(wearer);
            var before = member.Factions.Select(f => f.Id).OrderBy(f => f).ToList();
            Assert.That(factions.IsMember((wearer, member), "TSFMC"), Is.False);

            var brassard = entMan.SpawnAttachedTo("WGTrenchBrassardUn", at);
            Assert.That(inventory.TryEquip(wearer, brassard, "neck", force: true), Is.True, "The brassard would not go on.");
            Assert.That(member.Factions.Select(f => f.Id), Is.EquivalentTo(new[] { "TSFMC" }), "The wearer is not the army's alone.");
            Assert.That(inventory.TryUnequip(wearer, "neck", force: true), Is.True);
            Assert.That(member.Factions.Select(f => f.Id).OrderBy(f => f), Is.EqualTo(before), "Taking it off did not give the wearer back.");

            // A logger with a pocket and a world on it, and nobody to pay: nothing is lost.
            var loggers = entMan.System<Content.Server._WG.Rests.WGSurveyLoggerSystem>();
            var logger = entMan.SpawnAttachedTo("WGSurveyLogger", at);
            var comp = entMan.GetComponent<Content.Server._WG.Rests.WGSurveyLoggerComponent>(logger);
            comp.Surveys = 1;
            comp.Worlds = 1;
            Assert.That(loggers.Worth(comp), Is.EqualTo(comp.PricePerSurvey + comp.PricePerWorld));
            Assert.That(comp.PricePerSurvey, Is.GreaterThanOrEqualTo(150000f), "A pocket's survey pays too little for the trip.");
            var telephone = entMan.SpawnAttachedTo("WGTrenchFieldTelephone", at);
            var used = new Content.Shared.Interaction.InteractUsingEvent(wearer, logger, telephone, at);
            entMan.EventBus.RaiseLocalEvent(telephone, used);
            Assert.That(used.Handled, Is.True, "The telephone ignored a survey logger.");
            Assert.That(comp.Surveys + comp.Worlds, Is.EqualTo(2), "A caller with no account lost the survey.");
            Assert.That(loggers.Cash((logger, comp)), Is.EqualTo((int) (comp.PricePerSurvey + comp.PricePerWorld)));
            Assert.That(loggers.Worth(comp), Is.EqualTo(0f));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Two players far apart along the front are two parties, and both armies come up in front of each. With the second
    /// seed, a squad of the first party's stands nearer the second, too far along the line to be in front of it.
    /// </summary>
    [TestCase(null)]
    [TestCase(572115613)]
    public async Task EachPartyHasItsOwnWar(int? seed)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (_, ground, _, layers) = await Build(pair, seed);

        try
        {
            Vector2 first = default, second = default;
            await server.WaitPost(() =>
            {
                var front = entMan.GetComponent<WGTrenchFrontComponent>(ground);
                var world = entMan.System<WGTrenchWorldSystem>();
                var war = entMan.GetComponent<WGTrenchWarComponent>(ground);
                // The test world is small, so its lines are manned less far along than Vallum's.
                war.Forget = 80f;
                // Two points of no-man's-land well inside the world and too far apart to share a fight.
                var along = front.Plan.Front.Where(cell => cell.Length < Radius - 40)
                    .OrderBy(cell => front.Plan.Horizontal ? cell.X : cell.Y).ToList();
                first = world.Coordinates(ground, front, along[0]).Position;
                second = world.Coordinates(ground, front, along[^1]).Position;
                Assert.That((first - second).Length(), Is.GreaterThan(war.Forget + war.Party), "The test world is too small for two parties.");
                entMan.EnsureComponent<WGPlanetPreloadedComponent>(ground);
            });

            var viewer = await PlanetFixture.AttachViewer(pair, ground, first);
            var other = await server.AddDummySession();
            await server.WaitPost(() =>
            {
                entMan.EnsureComponent<GodmodeComponent>(viewer);
                var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, second));
                entMan.EnsureComponent<GodmodeComponent>(mob);
                server.PlayerMan.SetAttachedEntity(other, mob);
            });

            await pair.RunSeconds(14f);

            await server.WaitAssertion(() =>
            {
                var war = entMan.GetComponent<WGTrenchWarComponent>(ground);
                var squads = string.Join("; ", war.Squads.Select(squad => $"side {squad.Side} party {squad.Party} home {squad.Home} pending {squad.Pending}"));
                foreach (var party in new[] { first, second })
                {
                    for (var side = 0; side < 2; side++)
                    {
                        Assert.That(war.Squads.Any(squad => squad.Side == side && (squad.Home - party).Length() < war.Party + 10f), Is.True,
                            $"Side {side} has nobody in front of the party at {party}. Seed {entMan.GetComponent<WGTrenchFrontComponent>(ground).Seed}, squads: {squads}.");
                    }
                }
            });
        }
        finally
        {
            await server.RemoveAllDummySessions();
            await PlanetFixture.Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }
}
