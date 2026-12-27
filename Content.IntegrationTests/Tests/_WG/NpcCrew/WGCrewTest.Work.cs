#nullable enable
using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Repairable;
using Content.Shared._Mono.CCVar;
using Robust.Shared.Configuration;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared.Tools.Components;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    /// <summary>Finds the deckhand's own repair device without fetching a nearby spare.</summary>
    internal static EntityUid CarriedSrd(IEntityManager entities, EntityUid crew)
    {
        Assert.That(entities.System<MobNeedSystem>().TryMeet(crew, "Rebuild", null, out var met, fetch: false), Is.True);
        Assert.That(met.Carried && entities.HasComponent<ShipRepairToolComponent>(met.Item), Is.True);
        return met.Item!.Value;
    }

    /// <summary>Off-screen relief can finish repeated repairs without inheriting the first worker's cooldown.</summary>
    [Test]
    public async Task EngineerCoversBlockedDeckhand()
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(6, 0), 11, gravity: true);
        await RunTicks(30);
        var work = Server.System<WGCrewWorkSystem>();
        var jobs = Server.System<MobJobSystem>();
        var claims = Server.System<MobErrandSystem>();
        EntityUid worker = default, relief = default, wall = default;
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            // Keep the workers aboard while they wander between repair orders.
            for (var x = 0; x < 11; x++)
            for (var y = 0; y < 11; y++)
            {
                if (x is 0 or 10 || y is 0 or 10)
                    SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(x + 0.5f, y + 0.5f)));
            }

            var post = new EntityCoordinates(deck, new Vector2(2.5f, 5.5f));
            var crew = Server.System<WGCrewSystem>();
            worker = crew.SpawnCrewman(WGCrewRoles.Deckhand, post, "relief")!.Value;
            relief = crew.SpawnCrewman(WGCrewRoles.Engineer, post, "relief")!.Value;
            wall = SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(9.5f, 5.5f)));
            SEntMan.EnsureComponent<RepairableComponent>(wall);
        });

        for (var i = 0; i < 3; i++)
        {
            await Server.WaitAssertion(() =>
            {
                var damage = new DamageSpecifier();
                damage.DamageDict.Add("Blunt", 5);
                Server.System<DamageableSystem>().TryChangeDamage(wall, damage, ignoreResistances: true);
                jobs.Unreachable(worker, wall, MobJobFailure.Blocked);
                Assert.That(work.Advance(deck, "relief", WGCrewObjectiveKind.Repair, default), Is.EqualTo("working"));
                Assert.That(claims.Claimant(wall), Is.EqualTo(relief));
                Assert.That(Server.System<WGCrewSleepSystem>().StaysAwake(relief));
            });
            await WaitUntil(() => SEntMan.GetComponent<DamageableComponent>(wall).TotalDamage == 0
                && !work.HasJob(relief) && claims.Claimant(wall) == null, 900, () => Describe(relief));
            await RunTicks(Server.Timing.TickRate * 10);
        }

        await Server.WaitAssertion(() => Assert.That(jobs.Avoids(worker, wall), Is.False));
    }

    /// <summary>
    /// An engineer just out of reach of a wall, on a tile whose middle is in reach of it, takes the last step. The path
    /// there is the tile he stands on, and he waited on it instead of walking.
    /// </summary>
    [Test]
    public async Task EngineerTakesTheLastStepToAWall()
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(6, 0), 11, gravity: true);
        EntityUid wall = default, engineer = default;
        await Server.WaitPost(() =>
        {
            wall = SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(9.5f, 5.5f)));
            SEntMan.EnsureComponent<RepairableComponent>(wall);
        });
        // The wall goes into the navmesh before he looks for a way to it.
        await RunTicks(Ticks(2));
        var work = Server.System<WGCrewWorkSystem>();
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            engineer = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Engineer,
                new EntityCoordinates(deck, new Vector2(8.3f, 4.38f)), "last-step")!.Value;
            var damage = new DamageSpecifier();
            damage.DamageDict.Add("Blunt", 5);
            Server.System<DamageableSystem>().TryChangeDamage(wall, damage, ignoreResistances: true);
            Assert.That(work.Advance(deck, "last-step", WGCrewObjectiveKind.Repair, default), Is.EqualTo("working"));
            Assert.That(work.HasJob(engineer), Is.True);
        });

        // A worker who gets no nearer for 10 s gives the wall up, and nobody sends him again here.
        await WaitUntil(() => SEntMan.GetComponent<DamageableComponent>(wall).TotalDamage == 0, 900, () => Describe(engineer));
    }

    /// <summary>A hold longer than the stall window pauses a repair without giving up on the wall.</summary>
    [Test]
    public async Task HeldDeckhandResumesRepair()
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(6, 0), 11, gravity: true);
        await RunTicks(30);
        var work = Server.System<WGCrewWorkSystem>();
        var commands = Server.System<MobCommandSystem>();
        EntityUid worker = default, wall = default;
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            var post = new EntityCoordinates(deck, new Vector2(1.5f, 5.5f));
            worker = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand, post, "held")!.Value;
            wall = SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(9.5f, 5.5f)));
            SEntMan.EnsureComponent<RepairableComponent>(wall);
            var damage = new DamageSpecifier();
            damage.DamageDict.Add("Blunt", 5);
            Server.System<DamageableSystem>().TryChangeDamage(wall, damage, ignoreResistances: true);
            Assert.That(work.Advance(deck, "held", WGCrewObjectiveKind.Repair, default), Is.EqualTo("working"));
            Assert.That(commands.Command(worker, MobCommand.Hold(post, issuer: "test")));
        });
        await RunTicks(14 * Server.Timing.TickRate);
        await Server.WaitAssertion(() =>
        {
            Assert.That(work.HasJob(worker));
            Assert.That(SEntMan.GetComponent<DamageableComponent>(wall).TotalDamage > 0);
            commands.Clear(worker, "test");
        });
        await WaitUntil(() => SEntMan.GetComponent<DamageableComponent>(wall).TotalDamage == 0
            && !work.HasJob(worker), 1200, () => Describe(worker));
    }

    /// <summary>A deckhand walks for a real tank before resuming the repair that needs it.</summary>
    [Test]
    public async Task DeckhandWalksForAirAndReturnsToRepair()
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(6, 0), 11, gravity: true);
        await RunTicks(30);
        var inventory = Server.System<InventorySystem>();
        var eva = Server.System<MobEvaSystem>();
        var work = Server.System<WGCrewWorkSystem>();
        var claims = Server.System<MobErrandSystem>();
        EntityUid worker = default, wall = default, spare = default;
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            worker = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
                new EntityCoordinates(deck, new Vector2(3.5f, 5.5f)), "air-repair")!.Value;
            SEntMan.RemoveComponent<WGCrewVoidKitComponent>(worker);
            SEntMan.RemoveComponent<WGCrewSuitUpComponent>(worker);
            Server.System<NumobDebugSystem>().Watch(worker, true);
            wall = SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(1.5f, 5.5f)));
            SEntMan.EnsureComponent<RepairableComponent>(wall);
            var damage = new DamageSpecifier();
            damage.DamageDict.Add("Blunt", 5);
            Server.System<DamageableSystem>().TryChangeDamage(wall, damage, ignoreResistances: true);
            Assert.That(work.Advance(deck, "air-repair", WGCrewObjectiveKind.Repair, default), Is.EqualTo("working"));
            Assert.That(inventory.TryGetSlotEntity(worker, "pocket1", out var worn));
            var gas = SEntMan.GetComponent<GasTankComponent>(worn!.Value);
            gas.Air.Clear();
            gas.Air.SetMoles(Gas.Oxygen, 0.01f);
            spare = SEntMan.SpawnAtPosition("DoubleEmergencyOxygenTankFilled", new EntityCoordinates(deck, new Vector2(8.5f, 5.5f)));
            Assert.That(eva.SeekSpare(worker));
            Assert.That(claims.Claimant(spare), Is.EqualTo(worker));
            Assert.That(claims.Claimant(wall), Is.EqualTo(worker));
        });

        await WaitUntil(() => inventory.TryGetSlotEntity(worker, "pocket1", out var tank) && tank == spare, 900,
            () => $"The crew root should walk to the spare. stage={eva.Stage(worker)} work={work.Stage(worker)} low={eva.LowTank((worker, SEntMan.GetComponent<MobEvaComponent>(worker)))} {Server.System<NumobDebugSystem>().Explain(worker)} {Describe(worker)}");
        await Server.WaitAssertion(() =>
        {
            Server.System<NumobDebugSystem>().Watch(worker, false);
            Assert.That(eva.OnErrand(worker), Is.False);
            Assert.That(claims.Claimant(spare), Is.Null);
            Assert.That(SEntMan.GetComponent<DamageableComponent>(wall).TotalDamage > 0, Is.True);
            Assert.That(work.HasJob(worker));
        });
        await WaitUntil(() => SEntMan.GetComponent<DamageableComponent>(wall).TotalDamage == 0
            && !work.HasJob(worker), 1200, () => $"The original repair should resume. {Describe(worker)}");
        await Server.WaitAssertion(() => Assert.That(claims.Claimant(wall), Is.Null));
    }

    /// <summary>Low-air crew use a real spare and refuse further work when no usable reserve remains.</summary>
    [Test]
    public async Task CrewReplacesLowOxygenTank()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var position = new EntityCoordinates(deck, new Vector2(2.5f));
            var crew = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand, position, "eva")!.Value;
            SEntMan.GetComponent<HTNComponent>(crew).Enabled = false;
            var inventory = Server.System<InventorySystem>();
            Assert.That(inventory.TryGetSlotEntity(crew, "pocket1", out var old), Is.True);
            var oldGas = SEntMan.GetComponent<GasTankComponent>(old!.Value);
            oldGas.Air.Clear();
            oldGas.Air.SetMoles(Gas.Oxygen, 0.01f);
            var spare = SEntMan.SpawnAtPosition("DoubleEmergencyOxygenTankFilled", position);
            var eva = Server.System<WGCrewEvaSystem>();
            Assert.That(eva.Prepare(crew), Is.True);
            Assert.That(inventory.TryGetSlotEntity(crew, "pocket1", out var worn), Is.True);
            Assert.That(worn, Is.EqualTo(spare));
            Assert.That(SEntMan.EntityExists(old.Value), Is.True, "The old tank is not consumed or refilled.");
            Assert.That(oldGas.Air.Pressure < 300, Is.True);
            SEntMan.GetComponent<GasTankComponent>(spare).Air.Clear();
            Assert.That(eva.Prepare(crew), Is.False, "No infinite oxygen or empty-tank EVA.");
        });
    }

    /// <summary>The carried SRD restores missing snapshot tiles and structures through its normal do-after.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task CrewRebuildsSnapshot(bool structure)
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        var echo = config.GetCVar(MonoCVars.AreaEchoEnabled);
        await Client.WaitPost(() => config.SetCVar(MonoCVars.AreaEchoEnabled, false));
        try
        {
            var deck = await CreateDeck(new Vector2(6, 0), 5, gravity: true);
            EntityUid crew = default;
            var work = Server.System<WGCrewWorkSystem>();
            await Server.WaitAssertion(() =>
            {
                var wall = structure ? SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(3.5f, 2.5f))) : (EntityUid?) null;
                crew = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
                    new EntityCoordinates(deck, new Vector2(2.5f)), "rebuild")!.Value;
                SEntMan.GetComponent<HTNComponent>(crew).Enabled = false;
                if (wall is { } entity)
                    SEntMan.DeleteEntity(entity);
                else
                    Server.System<SharedMapSystem>().SetTile(deck,
                        SEntMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(deck), new Vector2i(3, 2), new Tile(0));
                Assert.That(work.Advance(deck, "rebuild", WGCrewObjectiveKind.Repair, default), Is.EqualTo("working"));
            });
            await WaitUntil(() =>
            {
                WGCrewTree.Step(SEntMan, crew, "WGCrewWorkCompound");
                return !work.Goal(crew, out _);
            }, 900, () => "The carried SRD should restore the missing part of the ship.");
            await Server.WaitAssertion(() => Assert.That(work.Advance(deck, "rebuild", WGCrewObjectiveKind.Repair, default), Is.EqualTo("complete")));
            await RunTicks(90);
        }
        finally
        {
            await Client.WaitPost(() => config.SetCVar(MonoCVars.AreaEchoEnabled, echo));
        }
    }

    /// <summary>A deckhand repairs damage and releases its work claim on death.</summary>
    [Test]
    public async Task CrewRepairsWithRealTool()
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        var echo = config.GetCVar(MonoCVars.AreaEchoEnabled);
        await Client.WaitPost(() => config.SetCVar(MonoCVars.AreaEchoEnabled, false));
        try
        {
            await AddAtmosphere();
            var deck = await CreateDeck(new Vector2(6, 0), 9, gravity: true);
            // He leaves a repair alone for minutes once he finds no path to it, so the deck's navmesh comes first.
            await RunTicks(Ticks(1));
            EntityUid crew = default, target = default, srd = default;
            var work = Server.System<WGCrewWorkSystem>();
            await Server.WaitAssertion(() =>
            {
                FillCrewTestAir(deck);
                var position = new EntityCoordinates(deck, new Vector2(2.5f));
                crew = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand, position, "repair")!.Value;
                target = SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(6.5f, 2.5f)));
                SEntMan.EnsureComponent<RepairableComponent>(target);
                var damage = new DamageSpecifier();
                damage.DamageDict.Add("Blunt", 5);
                Server.System<DamageableSystem>().TryChangeDamage(target, damage, ignoreResistances: true);
                Assert.That(SEntMan.GetComponent<DamageableComponent>(target).TotalDamage > 0, Is.True);
                srd = CarriedSrd(SEntMan, crew);
                Assert.That(Server.System<Content.Shared.Tools.Systems.SharedToolSystem>().HasQuality(crew, "Applicating"), Is.True,
                    $"Built-in qualities: {SEntMan.GetComponent<ToolComponent>(crew).Qualities}; target: {string.Join(',', SEntMan.GetComponent<RepairableComponent>(target).Qualities)}");
                Assert.That(work.Advance(deck, "repair", WGCrewObjectiveKind.Repair, default), Is.EqualTo("working"));
            });
            await WaitUntil(() => SEntMan.GetComponent<DamageableComponent>(target).TotalDamage == 0, 900,
                () => $"The crew should walk over and repair the wall. stage={work.Stage(crew)} goal={work.Goal(crew, out _)} eva={Server.System<Content.Server._WG.Numob.MobEvaSystem>().OnErrand(crew)} {Describe(crew)}");
            await Server.WaitAssertion(() =>
            {
                WGCrewTree.Step(SEntMan, crew, "WGCrewWorkCompound");
                Assert.That(work.Advance(deck, "repair", WGCrewObjectiveKind.Repair, default), Is.EqualTo("complete"));
                Assert.That(Server.System<MobErrandSystem>().Claimant(target), Is.Null);
                Server.System<MobStateSystem>().ChangeMobState(crew, MobState.Dead);
                Assert.That(SEntMan.HasComponent<ShipRepairToolComponent>(crew), Is.False);
                Assert.That(SEntMan.HasComponent<ShipRepairToolComponent>(srd), Is.True);
                Assert.That(work.Goal(crew, out _), Is.False);
                var replacement = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
                    new EntityCoordinates(deck, new Vector2(5.5f, 2.5f)), "relief")!.Value;
                var damage = new DamageSpecifier();
                damage.DamageDict.Add("Blunt", 5);
                Server.System<DamageableSystem>().TryChangeDamage(target, damage, ignoreResistances: true);
                Assert.That(work.Advance(deck, "relief", WGCrewObjectiveKind.Repair, default), Is.EqualTo("working"));
                Assert.That(Server.System<MobErrandSystem>().Claimant(target), Is.EqualTo(replacement));
            });
            await WaitUntil(() => SEntMan.GetComponent<DamageableComponent>(target).TotalDamage == 0
                && Server.System<MobErrandSystem>().Claimant(target) == null, 900,
                () => "The replacement crewman should repair the same wall and release its claim.");
            await RunTicks(90);
        }
        finally
        {
            await Client.WaitPost(() => config.SetCVar(MonoCVars.AreaEchoEnabled, echo));
        }
    }

    /// <summary>Cargo must be reached and carried home before a collection order completes.</summary>
    [TestCase(WGCrewObjectiveKind.Salvage, "SheetSteel1")]
    [TestCase(WGCrewObjectiveKind.Resupply, "Magazine45_ACPPistolFMJ")]
    public async Task CrewCarriesSuppliesHome(WGCrewObjectiveKind kind, string prototype)
    {
        var deck = await CreateDeck(new Vector2(6, 0), 5, gravity: true);
        var source = await CreateDeck(new Vector2(24, 0), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var home = new EntityCoordinates(deck, new Vector2(2.5f));
            var pickup = new EntityCoordinates(source, new Vector2(2.5f));
            var crew = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand, home, "cargo")!.Value;
            SEntMan.GetComponent<HTNComponent>(crew).Enabled = false;
            var item = SEntMan.SpawnAtPosition(prototype, pickup);
            var work = Server.System<WGCrewWorkSystem>();
            var hands = Server.System<SharedHandsSystem>();
            Assert.That(work.Advance(deck, "cargo", kind, source), Is.EqualTo("working"));
            WGCrewTree.Step(SEntMan, crew, "WGCrewWorkCompound");
            Assert.That(hands.IsHolding(crew, item, out _), Is.False, "A job must not remotely collect cargo.");
            Server.System<SharedTransformSystem>().SetCoordinates(crew, pickup);
            Assert.That(WGCrewTree.Step(SEntMan, crew, "WGCrewWorkCompound"), Is.EqualTo(HTNOperatorStatus.Finished));
            Assert.That(hands.IsHolding(crew, item, out _), Is.True);
            Assert.That(work.Goal(crew, out var destination), Is.True);
            Assert.That(destination.EntityId, Is.EqualTo(deck));
            Server.System<SharedTransformSystem>().SetCoordinates(crew, home);
            WGCrewTree.Step(SEntMan, crew, "WGCrewWorkCompound");
            Assert.That(hands.IsHolding(crew, item, out _), Is.False);
            Assert.That(SEntMan.GetComponent<TransformComponent>(item).GridUid, Is.EqualTo(deck));
            Assert.That(work.Advance(deck, "cargo", kind, source), Is.EqualTo("complete"));
            Assert.That(work.HasJob(crew), Is.False);
            var claims = Server.System<MobErrandSystem>();
            Assert.That(claims.Claimant(item), Is.Null);
            var next = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand, home, "relief")!.Value;
            Assert.That(claims.TryClaim(next, item, MobClaimPurpose.Transport));
            work.CancelWorker(crew);
            Assert.That(claims.Claimant(item), Is.EqualTo(next));
        });
    }

    /// <summary>A crewman with no live threat holsters his weapon as his duty starts.</summary>
    [Test]
    public async Task CrewHolstersWhenNoLiveThreatRemains()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 5, gravity: true);
        EntityUid crew = default;
        await Server.WaitAssertion(() =>
        {
            crew = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
                new EntityCoordinates(deck, new Vector2(2.5f)), "cleanup")!.Value;
            Assert.That(Server.System<Content.Server._WG.Numob.MobInventorySystem>().TryDraw(crew), Is.True);
        });
        await WaitUntil(() => !Server.System<Content.Server._WG.Numob.MobInventorySystem>().IsDrawn(crew), 300, () => Describe(crew));
    }
}
