#nullable enable
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN;
using Content.Server.NPC.HTN;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// Who owns what when numob's modes meet: the senses leave a plan's own target be, a pack's precondition only reads,
/// an attack command outranks morale and wariness, a mob without senses can still rethink, and one alert level says
/// how alert a mob is.
/// </summary>
[TestFixture]
[TestOf(typeof(MobSensesSystem))]
public sealed class NumobArbitrationTest
{
    // An NF mercenary: senses, a squad and morale from the Soldier trait.
    private const string Merc = NumobTestKit.Merc;

    // A hive xeno, as the pack tests use.
    private const string Body = "MobXeno";

    /// <summary>A sense pass keeps its hostile under its own key and leaves an errand's target, such as a puddle, alone.</summary>
    [Test]
    public async Task SensesLeaveErrandTargetTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 12, 5);
            var mob = NumobTestKit.Mob(entMan, Merc, NumobTestKit.Tile(map, 1, 2));
            var hostile = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 8, 2));
            var puddle = entMan.SpawnAttachedTo(null, NumobTestKit.Tile(map, 2, 2));
            var factions = entMan.System<NpcFactionSystem>();
            factions.ClearFactions(mob);
            factions.AddFaction(mob, "Syndicate");
            factions.ClearFactions(hostile);
            factions.AddFaction(hostile, "NanoTrasen");

            var htn = entMan.GetComponent<HTNComponent>(mob);
            htn.Blackboard.SetValue(NumobBlackboard.Target, puddle);
            var senses = entMan.GetComponent<MobSensesComponent>(mob);
            var sensing = entMan.System<MobSensesSystem>();
            sensing.RecordThreat((mob, senses), hostile);
            sensing.Refresh(mob, senses);

            Assert.Multiple(() =>
            {
                Assert.That(senses.Hostile, Is.EqualTo(hostile), "Precondition: the mob took the hostile.");
                Assert.That(htn.Blackboard.GetValue<EntityUid>(NumobBlackboard.Target), Is.EqualTo(puddle),
                    "the senses overwrote a target the plan did not take from them");
                Assert.That(htn.Blackboard.GetValue<EntityUid>(NumobBlackboard.Hostile), Is.EqualTo(hostile),
                    "the senses did not keep the hostile under their own key");
                Assert.That(senses.AlertLevel, Is.EqualTo(MobAlertLevel.Engaged), "a mob with a hostile is not engaged");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The alert level follows the alert's strength: a quiet one searches, a loud one alerts.</summary>
    [Test]
    public async Task AlertLevelFollowsAlertTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 6, 5);
            var mob = NumobTestKit.Mob(entMan, Merc, NumobTestKit.Tile(map, 1, 2));
            var senses = entMan.GetComponent<MobSensesComponent>(mob);
            var sensing = entMan.System<MobSensesSystem>();
            var point = entMan.System<SharedTransformSystem>().ToMapCoordinates(NumobTestKit.Tile(map, 4, 2));

            sensing.Refresh(mob, senses);
            Assert.That(senses.AlertLevel, Is.EqualTo(MobAlertLevel.Calm), "a mob with nothing near is not calm");

            sensing.Alert(mob, point, MobAlertKind.Quiet);
            sensing.Refresh(mob, senses);
            Assert.That(senses.AlertLevel, Is.EqualTo(MobAlertLevel.Searching), "a quiet alert did not make the mob search");

            sensing.Alert(mob, point, MobAlertKind.Loud);
            sensing.Refresh(mob, senses);
            Assert.That(senses.AlertLevel, Is.EqualTo(MobAlertLevel.Alerted), "a loud alert did not alert the mob");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Asking whether a pack mob shadows changes nothing; only its update decides and commits.</summary>
    [Test]
    public async Task PackPreconditionOnlyReadsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 16, 10);
            var packs = entMan.System<MobPackSystem>();
            var hostile = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 8, 5));
            var shadow = NumobTestKit.Mob(entMan, Body, NumobTestKit.Tile(map, 2, 5));
            var pack = entMan.EnsureComponent<MobPackComponent>(shadow);
            NumobTestKit.Freeze(entMan, timing, shadow, hostile);
            pack.NextCheck = TimeSpan.Zero;

            Assert.Multiple(() =>
            {
                Assert.That(packs.ShouldShadow(shadow), Is.False, "the read decided before the update did");
                Assert.That(pack.Target, Is.Null, "the read took a target");
                Assert.That(pack.NextCheck, Is.EqualTo(TimeSpan.Zero), "the read scheduled the next check");
            });

            Assert.That(packs.Reassess(shadow), Is.True, "Precondition: a pack mob alone at range shadows.");
            Assert.That(packs.ShouldShadow(shadow), Is.True, "the read did not report what the update decided");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An attack command outranks morale's regroup and flee and wariness, but never surrender.</summary>
    [Test]
    public async Task AttackCommandOutranksMoraleTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 4, 4);
            var mob = NumobTestKit.Mob(entMan, Merc, NumobTestKit.Tile(map, 1, 1));
            var morale = entMan.EnsureComponent<MobMoraleComponent>(mob);
            var wary = entMan.EnsureComponent<MobWaryComponent>(mob);
            var morals = entMan.System<MobMoraleSystem>();
            var wariness = entMan.System<MobWarySystem>();

            morale.State = MobMoraleState.Flee;
            wary.State = MobWaryState.Hold;
            Assert.Multiple(() =>
            {
                Assert.That(morals.GetActingState(mob), Is.EqualTo(MobMoraleState.Flee), "flight without a command did not stand");
                Assert.That(wariness.GetActingState(mob), Is.EqualTo(MobWaryState.Hold), "wariness without a command did not stand");
            });

            entMan.EnsureComponent<MobCommandComponent>(mob).Kind = MobCommandKind.Attack;
            Assert.Multiple(() =>
            {
                Assert.That(morals.GetActingState(mob), Is.EqualTo(MobMoraleState.Steady), "flight outranked an attack command");
                Assert.That(wariness.GetActingState(mob), Is.EqualTo(MobWaryState.Calm), "wariness outranked an attack command");
            });

            morale.State = MobMoraleState.Surrender;
            Assert.That(morals.GetActingState(mob), Is.EqualTo(MobMoraleState.Surrender), "an attack command undid a surrender");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A numob mob without senses is still asked to rethink, and replans at once.</summary>
    [Test]
    public async Task RethinkWithoutSensesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 4, 4);
            var mob = NumobTestKit.Mob(entMan, Merc, NumobTestKit.Tile(map, 1, 1));
            entMan.RemoveComponent<MobSensesComponent>(mob);
            var ai = entMan.GetComponent<NumobComponent>(mob);

            entMan.System<MobSensesSystem>().Rethink(mob);
            Assert.That(ai.Rethink, Is.True, "a mob without senses was not asked to rethink");
        });

        await pair.CleanReturnAsync();
    }
}
