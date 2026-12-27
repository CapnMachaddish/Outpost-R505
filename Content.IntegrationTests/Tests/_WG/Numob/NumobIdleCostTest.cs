#nullable enable
using System.Linq;
using Content.Server._WG.Numob;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Components;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Content.Server.NPC.Systems;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// What numob spends on mobs nobody is near: a chore keeps a mob awake in low energy, a walk in low energy is steered
/// on fewer ticks and still arrives, and a rescuer still finds its fallen from the shared list.
/// </summary>
[TestFixture]
[TestOf(typeof(NumobSystem))]
public sealed class NumobIdleCostTest
{
    /// <summary>Nested planner rollbacks survive writes to the original and either saved branch.</summary>
    [Test]
    public void PlannerCheckpointsAreIndependent()
    {
        var board = new NPCBlackboard();
        board.SetValue("before", 1);
        var outer = board.WgCheckpoint();
        var inner = board.WgCheckpoint();
        board.SetValue("before", 2);
        inner.Remove<int>("before");
        Assert.That(board.GetValue<int>("before"), Is.EqualTo(2));
        Assert.That(inner.ContainsKey("before"), Is.False);
        Assert.That(outer.GetValue<int>("before"), Is.EqualTo(1));
        outer.ReadOnly = true;
        var restored = outer.WgCheckpoint();
        outer.Clear();
        Assert.That(restored.ReadOnly, Is.False);
        Assert.That(restored.GetValue<int>("before"), Is.EqualTo(1));
    }

    /// <summary>An empty map sleeps idle NPCs until a player arrives and restarts perception.</summary>
    [Test]
    public async Task EmptyMapSleepsAndWakes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var ai = server.System<NumobSystem>();
        EntityUid mob = default;
        var passes = 0;
        await server.WaitPost(() => NumobTestKit.Floor(pair, map, 9, 9, gravity: true));
        await server.WaitRunTicks(3);
        await server.WaitPost(() =>
        {
            NumobTestKit.FillAir(pair, map);
            mob = NumobTestKit.Mob(entities, NumobTestKit.Merc, NumobTestKit.Tile(map, 4, 4), true);
            entities.GetComponent<HTNComponent>(mob).Enabled = true;
        });
        await server.WaitRunTicks(135);
        await server.WaitAssertion(() =>
        {
            var point = server.System<SharedTransformSystem>().GetMapCoordinates(mob);
            Assert.That(ai.IsFarFromPlayers(point, 32f), Is.True);
            Assert.That(ai.IsFarFromPlayers(point, 0f), Is.False);
            Assert.That(entities.HasComponent<ActiveNPCComponent>(mob), Is.False);
            Assert.That(entities.GetComponent<HTNComponent>(mob).PlanningJob, Is.Null);
            passes = entities.GetComponent<MobSensesComponent>(mob).Passes;
        });
        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<MobSensesComponent>(mob).Passes, Is.EqualTo(passes));
            var player = entities.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 5, 5));
            server.System<NpcFactionSystem>().ClearFactions(player);
            server.PlayerMan.SetAttachedEntity(pair.Player!, player);
        });
        await server.WaitRunTicks(150);
        await server.WaitAssertion(() =>
        {
            var point = server.System<SharedTransformSystem>().GetMapCoordinates(mob);
            Assert.That(ai.IsFarFromPlayers(point, 32f), Is.False);
            Assert.That(entities.HasComponent<ActiveNPCComponent>(mob), Is.True);
            Assert.That(entities.GetComponent<MobSensesComponent>(mob).Passes, Is.GreaterThan(passes));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChoreKeepsMobAwakeInLowEnergyTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 3, 3);
            var entMan = server.EntMan;
            var ai = entMan.System<NumobSystem>();
            var mob = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 1, 1), true);
            var senses = entMan.GetComponent<MobSensesComponent>(mob);

            Assert.That(ai.KeepAwake(mob, false, unhurried: true), Is.True, "a mob with a chore was let sleep");
            Assert.That(senses.LowEnergy, Is.True, "a chore nobody watches ran at full rate");
            ai.Thinks(mob, 1f / 30f, out _);
            Assert.That(senses.LowEnergy, Is.True, "a chore left low energy on its first think");
            senses.AlertUntil = TimeSpan.MaxValue;
            Assert.That(ai.KeepAwake(mob, false), Is.True);
            Assert.That(senses.LowEnergy, Is.False);
            senses.AlertUntil = TimeSpan.Zero;
            Assert.That(ai.KeepAwake(mob, true, unhurried: true), Is.True);
            Assert.That(senses.LowEnergy, Is.False, "a mob with a player near stayed in low energy");
        });

        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task LowEnergyWalkArrivesOnFewerSteersTest(bool far)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitPost(() => NumobTestKit.Floor(pair, map, 16, 3, gravity: true));
        await server.WaitRunTicks(30);
        await NumobTestKit.StayAwake(pair, async () =>
        {
            EntityUid mob = default;
            await server.WaitPost(() =>
            {
                mob = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 1, 1), true);
                var senses = entMan.GetComponent<MobSensesComponent>(mob);
                senses.NextSense = server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromHours(1);
                senses.LowEnergy = true;
                senses.Far = far;
                entMan.System<NPCSteeringSystem>().Register(mob, NumobTestKit.Tile(map, 14, 1));
            });

            var walking = 0;
            var steered = 0;
            var last = GameTick.Zero;
            var status = SteeringStatus.Moving;
            for (var i = 0; i < 900 && status == SteeringStatus.Moving; i++)
            {
                await server.WaitRunTicks(1);
                await server.WaitPost(() =>
                {
                    var steering = entMan.GetComponent<NPCSteeringComponent>(mob);
                    var senses = entMan.GetComponent<MobSensesComponent>(mob);
                    status = steering.Status;
                    if (steering.CurrentPath.Count > 0)
                    {
                        walking++;
                        if (senses.SteeredTick != last)
                            steered++;
                    }

                    last = senses.SteeredTick;
                });
            }

            Assert.Multiple(() =>
            {
                Assert.That(status, Is.EqualTo(SteeringStatus.InRange), "the walk did not arrive");
                Assert.That(walking, Is.GreaterThan(0), "Precondition: the mob never had a path to walk");
                Assert.That(steered, Is.LessThan(walking), "a low energy walk was steered on every tick");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RescuerFindsFallenAllyTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitPost(() => NumobTestKit.Floor(pair, map, 14, 3, gravity: true));
        await server.WaitRunTicks(30);
        await NumobTestKit.StayAwake(pair, async () =>
        {
            EntityUid rescuer = default;
            EntityUid fallen = default;
            await server.WaitAssertion(() =>
            {
                NumobTestKit.FillAir(pair, map);
                rescuer = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 1, 1), true);
                fallen = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 4, 1));
                entMan.SpawnAttachedTo("MedicalBed", NumobTestKit.Tile(map, 11, 1));
                entMan.EnsureComponent<MobRescueComponent>(rescuer);
                Assert.That(entMan.System<NumobSystem>().IsAlly(rescuer, fallen), Is.True, "Precondition: the two are no allies.");

                // A hand free to pull with.
                var hands = entMan.System<SharedHandsSystem>();
                foreach (var held in hands.EnumerateHeld(rescuer).ToArray())
                {
                    hands.TryDrop(rescuer, held, checkActionBlocker: false);
                }

                // A mercenary has no body parts: it goes critical at 100 damage and dies at 130.
                var blow = new DamageSpecifier { DamageDict = { ["Blunt"] = 110 } };
                entMan.System<DamageableSystem>().TryChangeDamage(fallen, blow, ignoreResistances: true);
                Assert.That(entMan.System<NumobSystem>().IsDowned(fallen), Is.True, "Precondition: the blow did not put the ally down.");
            });

            var taken = false;
            for (var i = 0; i < 30 && !taken; i++)
            {
                await server.WaitRunTicks(10);
                await server.WaitPost(() => taken = entMan.GetComponent<MobRescueComponent>(rescuer).Body == fallen);
            }

            Assert.That(taken, Is.True, "the rescuer never took on its fallen ally");
        });

        await pair.CleanReturnAsync();
    }
}
