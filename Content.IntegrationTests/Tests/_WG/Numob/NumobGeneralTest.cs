#nullable enable
using System.Numerics;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN.Preconditions;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// The parts that make numob a general brain: a higher command holds the one before it and lets it resume, a move that
/// stops getting closer fails, mobs find known places, players order only mobs that answer to them, a fed mob spares
/// its feeder, and the engagement rule gates the fight.
/// </summary>
[TestFixture]
public sealed class NumobGeneralTest
{
    // A cow: a numob family with its own root, which carries the command branches.
    private const string Mob = "MobCow";

    [TestPrototypes]
    private const string Prototypes = @"
- type: Tag
  id: WGTestTameFood

- type: entity
  id: WGTestTameFood
  components:
  - type: Tag
    tags:
    - WGTestTameFood
";

    /// <summary>A target removed after planning cannot be used for a tentacle attack.</summary>
    [Test]
    public async Task TentacleAttackSkipsDeletedTarget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var entities = pair.Server.EntMan;
            var goliath = entities.SpawnAttachedTo("MobGoliath", map.GridCoords);
            var target = entities.SpawnAttachedTo(Mob, map.GridCoords);
            entities.DeleteEntity(target);
            Assert.That(entities.System<NPCUseActionOnTargetSystem>().TryUseTentacleAttack(goliath, target), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HigherCommandResumesTheOneItHeldTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var commands = entMan.System<MobCommandSystem>();
            var mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            entMan.EnsureComponent<NumobComponent>(mob);
            var point = new EntityCoordinates(map.MapUid, new Vector2(6f, 0f));

            Assert.That(commands.Command(mob, MobCommand.Hold(point, issuer: "director")));
            Assert.That(commands.Command(mob, MobCommand.StandDown(issuer: "surrender", priority: MobCommand.Surrender)));
            Assert.That(commands.TryGetCommand(mob, out var kind, out var issuer));
            Assert.That(kind, Is.EqualTo(MobCommandKind.StandDown));
            Assert.That(issuer, Is.EqualTo("surrender"));

            commands.Clear(mob, "surrender");
            Assert.That(commands.TryGetCommand(mob, out kind, out issuer), "nothing resumed after the surrender was lifted");
            Assert.That(kind, Is.EqualTo(MobCommandKind.Hold));
            Assert.That(issuer, Is.EqualTo("director"));

            // Clearing the issuer of a held command drops it too.
            Assert.That(commands.Command(mob, MobCommand.StandDown(issuer: "surrender", priority: MobCommand.Surrender)));
            commands.Clear(mob, "director");
            commands.Clear(mob, "surrender");
            Assert.That(commands.Kind(mob), Is.EqualTo(MobCommandKind.None), "a cleared held command resumed");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MoveThatStopsGettingCloserFailsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var elsewhere = await pair.CreateTestMap();
        EntityUid mob = default;

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            entMan.EnsureComponent<NumobComponent>(mob);
            // A point on another map can never be walked to, and no path test on the mob's grid can say so.
            Assert.That(entMan.System<MobCommandSystem>().Command(mob, MobCommand.MoveTo(elsewhere.GridCoords, issuer: "test")));
        });

        var timing = server.ResolveDependency<IGameTiming>();
        var ticks = (int) ((MobCommandSystem.StallTime.TotalSeconds + 2) * timing.TickRate);
        await server.WaitRunTicks(ticks);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.System<MobCommandSystem>().Kind(mob), Is.EqualTo(MobCommandKind.None),
                "a move that never got closer did not fail");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FindsNearestFreePlaceTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var places = entMan.System<MobPlacesSystem>();
            var errands = entMan.System<MobErrandSystem>();
            NumobTestKit.Floor(pair, map, 8, 1);
            var mob = entMan.SpawnAttachedTo(Mob, NumobTestKit.Tile(map, 0, 0));
            var other = entMan.SpawnAttachedTo(Mob, NumobTestKit.Tile(map, 0, 0));
            var near = entMan.SpawnAttachedTo("Chair", NumobTestKit.Tile(map, 2, 0));
            var far = entMan.SpawnAttachedTo("Chair", NumobTestKit.Tile(map, 6, 0));
            var xforms = entMan.System<SharedTransformSystem>();
            xforms.AnchorEntity(near);
            xforms.AnchorEntity(far);

            Assert.That(places.TryFindPlace(mob, "WGPlaceSeat", 0f, out var seat), "no seat was found");
            Assert.That(seat, Is.EqualTo(near));

            Assert.That(errands.TryClaim(other, near), Is.True);
            Assert.That(places.TryFindPlace(mob, "WGPlaceSeat", 0f, out seat), "the free seat was not found");
            Assert.That(seat, Is.EqualTo(far), "a seat another mob claimed was picked");

            Assert.That(places.TryFindPlace(mob, "WGPlaceSeat", 3f, out _), Is.False, "a seat out of range was picked");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OrdersNeedAuthorityTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            entMan.EnsureComponent<NumobComponent>(mob);
            var stranger = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            Assert.That(entMan.System<MobOrdersSystem>().AnswersTo(mob, stranger), Is.False,
                "a mob takes orders from someone no module vouches for");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FedMobSparesItsFeederTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            entMan.EnsureComponent<NumobComponent>(mob);
            entMan.EnsureComponent<MobRulesComponent>(mob);
            var tame = entMan.EnsureComponent<MobTameComponent>(mob);
            tame.Food = new EntityWhitelist { Tags = new() { "WGTestTameFood" } };
            var feeder = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            var food = entMan.SpawnAttachedTo("WGTestTameFood", map.GridCoords);

            var offer = new MobOfferEvent(mob, feeder, food);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref offer);
            Assert.That(offer.Handled, "the mob did not take food it likes");
            Assert.That(tame.Fed.ContainsKey(feeder), "the feeder was not remembered");

            var judge = new MobJudgeHostileEvent(mob, feeder);
            judge.Rule(MobVerdict.Engage);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref judge);
            Assert.That(judge.Verdict, Is.EqualTo(MobVerdict.Ignore), "the fed mob still goes after its feeder");

            var stranger = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            var other = new MobJudgeHostileEvent(mob, stranger);
            other.Rule(MobVerdict.Engage);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref other);
            Assert.That(other.Verdict, Is.EqualTo(MobVerdict.Engage), "the fed mob spares someone who never fed it");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EngagementGatesTheFightTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var timing = server.ResolveDependency<IGameTiming>();
            var mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            entMan.EnsureComponent<NumobComponent>(mob);
            var rules = entMan.EnsureComponent<MobRulesComponent>(mob);
            var senses = entMan.EnsureComponent<MobSensesComponent>(mob);
            var blackboard = entMan.GetComponent<HTNComponent>(mob).Blackboard;
            var mayFight = new MobMayFightPrecondition();
            IoCManager.InjectDependencies(mayFight);
            mayFight.Initialize(entMan.EntitySysManager);

            rules.Engagement = MobEngagement.OnSight;
            Assert.That(mayFight.IsMet(blackboard), "an on-sight mob may not fight");

            rules.Engagement = MobEngagement.WhenAttacked;
            senses.Threat = null;
            Assert.That(mayFight.IsMet(blackboard), Is.False, "a when-attacked mob fights unprovoked");
            var attacker = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            senses.Threat = attacker;
            senses.ThreatUntil = timing.CurTime + TimeSpan.FromSeconds(30);
            Assert.That(mayFight.IsMet(blackboard), "a when-attacked mob may not answer an attack");

            rules.Engagement = MobEngagement.Never;
            Assert.That(mayFight.IsMet(blackboard), Is.False, "a never mob fights");
            Assert.That(entMan.System<MobCommandSystem>().Command(mob, MobCommand.Attack(attacker, issuer: "test")));
            Assert.That(mayFight.IsMet(blackboard), "an attack command did not let a never mob fight");
        });

        await pair.CleanReturnAsync();
    }
}
