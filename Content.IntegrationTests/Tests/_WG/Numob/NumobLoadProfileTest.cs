#nullable enable
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.GroundCover;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Damage.Systems;
using Content.Shared.NPC;
using Content.Server.NPC.HTN;
using Content.Server.Power.EntitySystems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Atmos;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Prometheus;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// Spawns armed numob humanoids on an open deck, either idle or as two sides in a gunfight, a ship crew against
/// boarders on a ship that moves every tick, or civilians working a settlement, with a player standing by so they stay
/// awake, and prints what the tick, the numob systems, the NPC systems and the other AI modules cost per tick. Run by
/// hand when weighing numob's cost. Its cases run one at a time: the system timings are process-wide.
/// </summary>
[TestFixture, Explicit, NonParallelizable]
public sealed class NumobLoadProfileTest
{
    // An NF mercenary, whose kit is a pistol with magazines.
    private const string Mob = "MobMercenarySoldierPistol";
    private const int Width = 50;
    private const int Height = 30;
    private const int WarmTicks = 150;
    private const int MeasureTicks = 300;

    // Wolfgate AI modules outside numob and upstream NPC, counted in the AI totals and printed as their own line.
    private static readonly string[] OtherAiNamespaces =
    {
        "Content.Server._WG.NpcCrew", "Content.Server._WG.NpcIntents", "Content.Server._WG.Traders",
    };

    [TestCase(0, false)]
    [TestCase(25, false)]
    [TestCase(50, false)]
    [TestCase(100, false)]
    [TestCase(25, true)]
    [TestCase(50, true)]
    [TestCase(100, true)]
    [TestCase(200, false)]
    [TestCase(200, true)]
    public Task ProfileMobs(int count, bool fight) => MeasureMobs(count, fight, true);

    /// <summary>Compare the cost of the same population after the last player leaves the map.</summary>
    [Test]
    public Task ProfileEmptyMap() => MeasureMobs(100, false, false);

    private async Task MeasureMobs(int count, bool fight, bool watched)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mobs = new List<EntityUid>();

        await server.WaitPost(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(Atmospherics.T20C));
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -Width / 2; x < Width / 2; x++)
            {
                for (var y = -Height / 2; y < Height / 2; y++)
                {
                    tiles.Add((new Vector2i(x, y), map.Tile.Tile));
                }
            }

            server.System<SharedMapSystem>().SetTiles(map.Grid, map.Grid.Comp, tiles);

            // NPCs with no living player within npc.player_pause_distance sleep, and a ghost doesn't count. The player
            // stands at the top edge with no faction, so no mob takes him for a hostile.
            var factions = server.System<NpcFactionSystem>();
            var godmode = server.System<GodmodeSystem>();
            if (watched)
            {
                var player = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, new Vector2(0.5f, Height / 2 - 1.5f)));
                factions.ClearFactions(player);
                godmode.EnableGodmode(player);
                server.PlayerMan.SetAttachedEntity(pair.Player!, player);
            }

            // Two blocks 6 tiles apart, in sight of each other when they fight; ten abreast past 100 mobs, so every mob
            // stays on the deck and within the player's wake range.
            var abreast = count > 100 ? 10 : 5;
            for (var i = 0; i < count; i++)
            {
                var side = i % 2;
                var rank = i / 2;
                var tile = new Vector2(side == 0 ? -3 - rank % abreast : 3 + rank % abreast, rank / abreast * 2 - Height / 2 + 2);
                var mob = entMan.SpawnAttachedTo(Mob, new EntityCoordinates(map.Grid, tile + new Vector2(0.5f, 0.5f)));
                entMan.AddComponent<NumobComponent>(mob);
                if (fight)
                {
                    // Neither side dies, so the fight lasts the whole measurement.
                    factions.ClearFactions(mob);
                    factions.AddFaction(mob, side == 0 ? "NanoTrasen" : "Syndicate");
                    godmode.EnableGodmode(mob);
                }

                mobs.Add(mob);
            }
        });

        await server.WaitRunTicks(WarmTicks);
        await Measure(pair, mobs, $"{count} mobs, {(!watched ? "empty map" : fight ? "fighting" : "idle")}", null, fight);

        await server.WaitPost(() =>
        {
            foreach (var mob in mobs)
            {
                entMan.DeleteEntity(mob);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Ship crew holding their deck against godmode boarders while the ship flies and turns under them every tick, so
    /// every remembered point and heading is on a moving grid.
    /// </summary>
    [TestCase(6, 6)]
    public async Task ProfileCrewOnMovingShip(int crew, int boarders)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mobs = new List<EntityUid>();
        var grid = map.Grid.Owner;

        await server.WaitPost(() =>
        {
            NumobTestKit.Floor(pair, map, 24, 16, gravity: true);
            var godmode = server.System<GodmodeSystem>();
            var factions = server.System<NpcFactionSystem>();
            var player = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(12.5f, 15.5f)));
            factions.ClearFactions(player);
            godmode.EnableGodmode(player);
            server.PlayerMan.SetAttachedEntity(pair.Player!, player);

            var crews = server.System<WGCrewSystem>();
            for (var i = 0; i < crew; i++)
            {
                var hand = crews.SpawnCrewman(WGCrewRoles.Deckhand, new EntityCoordinates(grid, new Vector2(2.5f + i % 3 * 2, 3.5f + i / 3 * 3)), "profile")!.Value;
                godmode.EnableGodmode(hand);
                mobs.Add(hand);
            }

            // Boarders of a faction the crew fights on sight, at the far end of the deck.
            for (var i = 0; i < boarders; i++)
            {
                var boarder = entMan.SpawnAttachedTo(Mob, new EntityCoordinates(grid, new Vector2(14.5f - i % 3 * 2, 3.5f + i / 3 * 3)));
                entMan.AddComponent<NumobComponent>(boarder);
                factions.ClearFactions(boarder);
                factions.AddFaction(boarder, "SimpleHostile");
                godmode.EnableGodmode(boarder);
                mobs.Add(boarder);
            }
        });

        var xforms = server.System<SharedTransformSystem>();
        var step = 0;
        void Fly()
        {
            step++;
            xforms.SetWorldPosition(grid, new Vector2(step * 0.05f, MathF.Sin(step * 0.01f) * 4f));
            xforms.SetWorldRotation(grid, Angle.FromDegrees(step * 0.2f));
        }

        for (var i = 0; i < WarmTicks; i++)
        {
            await server.WaitPost(Fly);
            await server.WaitRunTicks(1);
        }

        await Measure(pair, mobs, $"{crew} crew against {boarders} boarders on a moving ship", Fly, true);

        await server.WaitPost(() =>
        {
            foreach (var mob in mobs)
            {
                entMan.DeleteEntity(mob);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Settlement civilians making rounds at fewer desks than there are workers, with seats, bins and food and drink
    /// vendors on the same grid; some start hungry, thirsty or near the end of a shift so every errand runs.
    /// </summary>
    [TestCase(100)]
    public async Task ProfileCivilians(int count)
    {
        const int width = 36;
        const int height = 24;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mobs = new List<EntityUid>();
        var desks = new List<EntityUid>();

        await server.WaitPost(() => NumobTestKit.Floor(pair, map, width, height, gravity: true));
        await server.WaitRunTicks(2);
        await server.WaitPost(() =>
        {
            // A laid floor starts as vacuum, which civilians would flee.
            NumobTestKit.FillAir(pair, map);
            var factions = server.System<NpcFactionSystem>();
            var godmode = server.System<GodmodeSystem>();
            var player = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, width / 2, height - 1));
            factions.ClearFactions(player);
            godmode.EnableGodmode(player);
            server.PlayerMan.SetAttachedEntity(pair.Player!, player);

            // Two rows of desks, fewer than the workers so they queue for them, each due again soon after a visit.
            for (var x = 8; x < 28; x++)
            {
                foreach (var y in new[] { 17, 20 })
                {
                    var desk = entMan.SpawnAttachedTo("WGCivilianDesk", NumobTestKit.Tile(map, x, y));
                    var post = entMan.GetComponent<MobWorkPostComponent>(desk);
                    post.Duration = TimeSpan.FromSeconds(2);
                    post.Interval = TimeSpan.FromSeconds(20);
                    desks.Add(desk);
                }
            }

            for (var x = 3; x < 33; x++)
            {
                entMan.SpawnAttachedTo("Chair", NumobTestKit.Tile(map, x, 3));
            }

            for (var y = 6; y < 22; y += 3)
            {
                entMan.SpawnAttachedTo("DisposalUnit", NumobTestKit.Tile(map, 1, y));
            }

            // Vendors need no power here, as MobFindVendorOperator skips an unpowered one.
            var power = server.System<PowerReceiverSystem>();
            for (var i = 0; i < 4; i++)
            {
                var vendor = entMan.SpawnAttachedTo(i % 2 == 0 ? "VendingMachineCola" : "VendingMachineSnack", NumobTestKit.Tile(map, 34, 6 + i * 3));
                power.SetNeedsPower(vendor, false);
            }

            var hungers = server.System<HungerSystem>();
            var thirsts = server.System<ThirstSystem>();
            for (var i = 0; i < count; i++)
            {
                var mob = entMan.SpawnAttachedTo("WGMobCivilian", NumobTestKit.Tile(map, 8 + i % 20, 6 + i / 20 % 5 * 2));
                switch (i % 5)
                {
                    case 1:
                        var hunger = entMan.GetComponent<HungerComponent>(mob);
                        hungers.SetHunger(mob, hunger.Thresholds[HungerThreshold.Peckish] - 1f, hunger);
                        break;
                    case 2:
                        var thirst = entMan.GetComponent<ThirstComponent>(mob);
                        thirsts.SetThirst(mob, thirst, thirst.ThirstThresholds[ThirstThreshold.Thirsty] - 1f);
                        break;
                    case 3:
                        // Goes off duty within the run and looks for a seat.
                        var worker = entMan.GetComponent<MobWorkerComponent>(mob);
                        worker.Shift = TimeSpan.FromSeconds(6);
                        worker.Break = TimeSpan.FromSeconds(20);
                        break;
                }

                mobs.Add(mob);
            }
        });

        await server.WaitRunTicks(WarmTicks);
        var due = new Dictionary<EntityUid, TimeSpan>();
        await server.WaitPost(() =>
        {
            foreach (var desk in desks)
            {
                due[desk] = entMan.GetComponent<MobWorkPostComponent>(desk).Due;
            }
        });

        await Measure(pair, mobs, $"{count} civilians at {desks.Count} desks", null, false,
            mob => entMan.TryGetComponent<MobWorkerComponent>(mob, out var worker) && worker.Post != null);

        var visits = 0;
        await server.WaitPost(() => visits = desks.Count(d => entMan.GetComponent<MobWorkPostComponent>(d).Due != due[d]));
        TestContext.Out.WriteLine($"  desks visited during measurement {visits}/{desks.Count}");
        Assert.That(visits, Is.Positive, "No worker finished a desk visit during measurement. Rejecting idle timings.");

        await server.WaitPost(() =>
        {
            foreach (var mob in mobs)
            {
                entMan.DeleteEntity(mob);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Prints what the tick, the numob systems and the NPC systems cost per tick over the measurement, running
    /// <paramref name="everyTick"/> before each tick when given, and the share of mobs <paramref name="working"/>
    /// counts when given.
    /// </summary>
    private static async Task Measure(TestPair pair, List<EntityUid> mobs, string title, Action? everyTick, bool expectContact,
        Func<EntityUid, bool>? working = null)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var step = everyTick == null ? 30 : 1;
        var systems = server.ResolveDependency<IEntitySystemManager>();
        var histogram = (Histogram) typeof(EntitySystemManager)
            .GetField("_tickUsageHistogram", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var types = systems.GetEntitySystemTypes().GroupBy(t => t.Name).ToDictionary(g => g.Key, g => g.First());
        var before = types.Keys.ToDictionary(n => n, n => histogram.WithLabels(n).Sum);

        // How many mobs wait on a plan and how many see a hostile, sampled through the measurement.
        var planning = 0;
        var queuedWithoutPlan = 0;
        var repeated = 0;
        var attempts = new Dictionary<EntityUid, HTNPlanJob>();
        var engaged = 0;
        var awake = 0;
        var planned = 0;
        var busy = 0;
        var samples = 0;
        void Sample()
        {
            samples++;
            foreach (var mob in mobs)
            {
                if (entMan.TryGetComponent<HTNComponent>(mob, out var htn) && htn.PlanningJob is { } attempt)
                {
                    planning++;
                    if (htn.Plan == null)
                        queuedWithoutPlan++;
                    if (attempts.GetValueOrDefault(mob) == attempt)
                        repeated++;
                    attempts[mob] = attempt;
                }
                if (entMan.TryGetComponent<MobSensesComponent>(mob, out var senses) && senses.Hostile != null)
                    engaged++;
                if (entMan.HasComponent<ActiveNPCComponent>(mob))
                    awake++;
                if (htn?.Plan != null)
                    planned++;
                if (working?.Invoke(mob) == true)
                    busy++;
            }
        }

        systems.MetricsEnabled = true;
        var wall = Stopwatch.StartNew();
        for (var tick = 0; tick < MeasureTicks; tick += step)
        {
            if (everyTick != null)
                await server.WaitPost(everyTick);

            await server.WaitRunTicks(step);
            if ((tick + step) % 30 == 0)
                await server.WaitPost(Sample);
        }

        wall.Stop();
        systems.MetricsEnabled = false;

        var spent = types.Keys.ToDictionary(n => n, n => (histogram.WithLabels(n).Sum - before[n]) / MeasureTicks * 1000);
        bool Numob(string name) => types[name].Namespace?.StartsWith("Content.Server._WG.Numob") == true;
        bool Npc(string name) => types[name].Namespace?.StartsWith("Content.Server.NPC") == true;
        bool OtherAi(string name) => OtherAiNamespaces.Any(n => types[name].Namespace?.StartsWith(n) == true);
        bool Ai(string name) => Numob(name) || Npc(name) || OtherAi(name);
        var alive = 0;
        await server.WaitPost(() => alive = mobs.Count(m => entMan.EntityExists(m) && server.System<MobStateSystem>().IsAlive(m)));

        if (expectContact)
            Assert.That(engaged, Is.Positive, "No hostile contact during measurement. Rejecting idle timings.");

        var count = mobs.Count;
        TestContext.Out.WriteLine($"{title}, {MeasureTicks} ticks at {server.Timing.TickRate} tps, {alive} alive");
        if (count > 0)
            TestContext.Out.WriteLine($"  awake {awake / (double) samples / count * 100:F0}%, holding a plan {planned / (double) samples / count * 100:F0}%");
        if (count > 0 && working != null)
            TestContext.Out.WriteLine($"  working {busy / (double) samples / count * 100:F0}%");

        TestContext.Out.WriteLine($"  tick (wall)    {wall.Elapsed.TotalMilliseconds / MeasureTicks,8:F3} ms");
        TestContext.Out.WriteLine($"  all systems    {spent.Values.Sum(),8:F3} ms");
        TestContext.Out.WriteLine($"  numob systems  {spent.Where(p => Numob(p.Key)).Sum(p => p.Value),8:F3} ms");
        TestContext.Out.WriteLine($"  NPC systems    {spent.Where(p => Npc(p.Key)).Sum(p => p.Value),8:F3} ms (HTN planning and operators run in NPCSystem)");
        TestContext.Out.WriteLine($"  other AI       {spent.Where(p => OtherAi(p.Key)).Sum(p => p.Value),8:F3} ms ({string.Join(", ", OtherAiNamespaces.Select(n => n.Split('.')[^1]))})");
        TestContext.Out.WriteLine($"  AI total       {spent.Where(p => Ai(p.Key)).Sum(p => p.Value),8:F3} ms");
        TestContext.Out.WriteLine($"  pending without an active plan {queuedWithoutPlan}/{samples * count}, same attempt after 30 ticks {repeated}");
        TestContext.Out.WriteLine($"  waiting on a plan {(samples > 0 && count > 0 ? planning / (double) samples / count * 100 : 0),5:F1}% of mobs, seeing a hostile {(samples > 0 && count > 0 ? engaged / (double) samples / count * 100 : 0),5:F1}%");
        foreach (var (name, ms) in spent.Where(p => Ai(p.Key)).OrderByDescending(p => p.Value).Take(14))
        {
            TestContext.Out.WriteLine($"    {name,-32} {ms,8:F3} ms");
        }

        TestContext.Out.WriteLine("  Top systems overall:");
        foreach (var (name, ms) in spent.OrderByDescending(p => p.Value).Take(10))
        {
            TestContext.Out.WriteLine($"    {name,-32} {ms,8:F3} ms");
        }

    }
}
