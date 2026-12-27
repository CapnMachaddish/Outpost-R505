using System;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN.Preconditions;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;
using Content.Server.NPC.HTN;
using Content.Shared._WG.CCVar;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// The command API: a numob mob takes a move and finishes it once there, a command runs out, an attack makes the
/// target known and hostile until it is down, stand down holds the fight, another issuer's order of lower priority is
/// refused, and a command wakes a dormant mob.
/// </summary>
[TestFixture]
[TestOf(typeof(MobCommandSystem))]
public sealed class MobCommandTest
{
    // A cow: a numob family with its own root, which carries the command branches too.
    private const string Mob = "MobCow";

    [Test]
    public async Task MoveIsDoneOnceThereTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid mob = default;
        EntityCoordinates point = default;

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var commands = entMan.System<MobCommandSystem>();
            mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            entMan.EnsureComponent<NumobComponent>(mob);
            // Off the grid, so the point operator walks there directly instead of waiting on a path.
            point = new EntityCoordinates(map.MapUid, new Vector2(6f, 0f));

            Assert.That(commands.Command(mob, MobCommand.MoveTo(point, 1f, issuer: "test")), "a numob mob refused a move");
            Assert.That(commands.TryGetCommand(mob, out var kind, out var issuer));
            Assert.That(kind, Is.EqualTo(MobCommandKind.Move));
            Assert.That(issuer, Is.EqualTo("test"));

            var blackboard = entMan.GetComponent<HTNComponent>(mob).Blackboard;
            var away = new MobCommandPrecondition { Kinds = new() { MobCommandKind.Move }, AtGoal = false };
            away.Initialize(entMan.EntitySysManager);
            Assert.That(away.IsMet(blackboard), "the move branch is not open while away from the point");

            var pick = new MobPickCommandPointOperator();
            IoCManager.InjectDependencies(pick);
            pick.Initialize(entMan.EntitySysManager);
            var (valid, effects) = pick.Plan(blackboard, default).GetAwaiter().GetResult();
            Assert.That(valid, "the command point did not plan");
            Assert.That(effects![pick.TargetKey], Is.EqualTo(point));
            Assert.That(effects[pick.RangeKey], Is.EqualTo(1f));

            // Put him there, as the walk would.
            entMan.System<SharedTransformSystem>().SetCoordinates(mob, point);
        });

        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            var commands = server.EntMan.System<MobCommandSystem>();
            Assert.That(commands.TryGetCommand(mob, out _, out _), Is.False, "the move did not end once there");
            Assert.That(server.EntMan.GetComponent<MobLeashComponent>(mob).Home, Is.EqualTo(point),
                "the point the move ended at is not the mob's new home");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CommandRunsOutTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid mob = default;

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            entMan.EnsureComponent<NumobComponent>(mob);
            var commands = entMan.System<MobCommandSystem>();
            Assert.That(commands.Command(mob, MobCommand.Hold(map.GridCoords, duration: TimeSpan.FromSeconds(0.2))));

            // Another issuer's clear leaves it alone.
            commands.Clear(mob, "someone else");
            Assert.That(commands.Kind(mob), Is.EqualTo(MobCommandKind.Hold));
        });

        await server.WaitRunTicks(90);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.System<MobCommandSystem>().Kind(mob), Is.EqualTo(MobCommandKind.None),
                "the hold outlasted its time");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SuspendedOrderExpiresDuringOverride()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var commands = server.System<MobCommandSystem>();
        EntityUid mob = default;
        await server.WaitAssertion(() =>
        {
            mob = server.EntMan.SpawnAttachedTo(Mob, map.GridCoords);
            server.EntMan.EnsureComponent<NumobComponent>(mob);
            Assert.That(commands.Command(mob, MobCommand.Hold(map.GridCoords,
                duration: TimeSpan.FromSeconds(0.2), issuer: "patrol")));
            Assert.That(commands.Command(mob, MobCommand.StandDown(issuer: "override", priority: MobCommand.Surrender)));
            Assert.That(server.EntMan.GetComponent<MobCommandComponent>(mob).Suspended, Has.Count.EqualTo(1));
        });
        await server.WaitRunTicks(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(commands.Kind(mob), Is.EqualTo(MobCommandKind.StandDown));
            Assert.That(server.EntMan.GetComponent<MobCommandComponent>(mob).Suspended, Is.Empty);
            commands.Clear(mob, "override");
            Assert.That(commands.Kind(mob), Is.EqualTo(MobCommandKind.None));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AttackMarksTheTargetUntilDownTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid target = default;

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            target = entMan.SpawnAttachedTo(Mob, map.GridCoords.Offset(new Vector2(4f, 0f)));
            entMan.EnsureComponent<NumobComponent>(mob);
            var commands = entMan.System<MobCommandSystem>();
            var factions = entMan.System<NpcFactionSystem>();

            Assert.That(commands.Command(mob, MobCommand.Attack(target)));
            var senses = entMan.GetComponent<MobSensesComponent>(mob);
            Assert.That(senses.Known.Exists(known => known.Uid == target), "the attack target is not known");
            Assert.That(factions.GetHostiles(mob).ToList(), Does.Contain(target), "the attack target is not hostile to it");

            entMan.System<MobStateSystem>().ChangeMobState(target, MobState.Dead);
        });

        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            Assert.That(entMan.System<MobCommandSystem>().Kind(mob), Is.EqualTo(MobCommandKind.None), "the attack outlived its target");
            Assert.That(entMan.System<NpcFactionSystem>().GetHostiles(mob).ToList(), Does.Not.Contain(target), "the aggro was not taken back");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FollowAnythingAndKeepAggroFromAHitTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid follower = default;
        EntityUid crate = default;

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var commands = entMan.System<MobCommandSystem>();
            var factions = entMan.System<NpcFactionSystem>();

            // Something to follow that isn't a mob.
            follower = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            entMan.EnsureComponent<NumobComponent>(follower);
            crate = entMan.SpawnAttachedTo("CrateGenericSteel", map.GridCoords.Offset(new Vector2(2f, 0f)));
            Assert.That(commands.Command(follower, MobCommand.Follow(crate)));

            // An attack target that hits back keeps its aggro once the order is called off.
            var mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            var target = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(4f, 0f)));
            entMan.EnsureComponent<NumobComponent>(mob);
            Assert.That(commands.Command(mob, MobCommand.Attack(target)));
            var senses = entMan.System<MobSensesSystem>();
            senses.RecordThreat((mob, entMan.GetComponent<MobSensesComponent>(mob)), target, 5f);
            commands.Clear(mob);
            Assert.That(factions.GetHostiles(mob).ToList(), Does.Contain(target), "a target that hit the mob lost its aggro with the order");

            // One that never hit it doesn't.
            var other = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(-4f, 0f)));
            Assert.That(commands.Command(mob, MobCommand.Attack(other)));
            commands.Clear(mob);
            Assert.That(factions.GetHostiles(mob).ToList(), Does.Not.Contain(other), "the order's aggro outlived it");
        });

        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
            Assert.That(server.EntMan.System<MobCommandSystem>().Kind(follower), Is.EqualTo(MobCommandKind.Follow),
                "following a crate failed because it isn't alive"));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StandDownAndRefusalsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var commands = entMan.System<MobCommandSystem>();
            var plain = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            Assert.That(commands.Command(plain, MobCommand.StandDown()), Is.False, "a mob without numob took a command");

            var mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            entMan.EnsureComponent<NumobComponent>(mob);
            Assert.That(commands.Command(mob, MobCommand.MoveTo(EntityCoordinates.Invalid)), Is.False, "a move to nowhere was taken");
            Assert.That(commands.Command(mob, MobCommand.StandDown(issuer: "test")));
            Assert.That(commands.MayFight(mob), Is.False, "a stood-down mob may still fight");

            var blackboard = entMan.GetComponent<HTNComponent>(mob).Blackboard;
            var standDown = new MobCommandPrecondition { Kinds = new() { MobCommandKind.StandDown } };
            standDown.Initialize(entMan.EntitySysManager);
            Assert.That(standDown.IsMet(blackboard));

            commands.Clear(mob, "test");
            Assert.That(standDown.IsMet(blackboard), Is.False, "the issuer's clear did not end it");
            Assert.That(commands.MayFight(mob), "a mob with no command may not fight");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LowerPriorityIsRefusedTest()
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

            Assert.That(commands.Command(mob, MobCommand.StandDown(issuer: "surrender", priority: MobCommand.Surrender)));
            Assert.That(commands.Command(mob, MobCommand.Hold(point, issuer: "encounter", priority: MobCommand.Encounter)), Is.False,
                "an encounter's order replaced a surrender");
            Assert.That(commands.TryGetCommand(mob, out var kind, out var issuer));
            Assert.That(kind, Is.EqualTo(MobCommandKind.StandDown));
            Assert.That(issuer, Is.EqualTo("surrender"));

            // Its own issuer may replace it at any priority.
            Assert.That(commands.Command(mob, MobCommand.Hold(point, issuer: "surrender")), "the issuer could not replace its own order");
            Assert.That(commands.Command(mob, MobCommand.Hold(point, issuer: "encounter", priority: MobCommand.Encounter)),
                "a higher priority was refused");
            Assert.That(commands.Command(mob, MobCommand.MoveTo(point, issuer: "director")), Is.False,
                "a director's order replaced an encounter's");
            Assert.That(commands.Command(mob, MobCommand.MoveTo(point, issuer: "other", priority: MobCommand.Encounter)),
                "an equal priority was refused");
            Assert.That(commands.Kind(mob), Is.EqualTo(MobCommandKind.Move));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A mob numob doesn't run takes commands too, when its tree carries the command branches.</summary>
    [Test]
    public async Task TreeWithCommandBranchesTakesCommandsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var commands = entMan.System<MobCommandSystem>();
            // A cavern person: a stock HTN tree with the numob command subtrees, and a family that never converts.
            var person = entMan.SpawnAttachedTo("WGMobLostSurveyor", map.GridCoords);
            var point = new EntityCoordinates(map.MapUid, new Vector2(6f, 0f));

            Assert.That(entMan.HasComponent<NumobComponent>(person), Is.False, "Precondition: numob doesn't run him.");
            Assert.That(commands.Command(person, MobCommand.MoveTo(point, fight: false, issuer: "test")),
                "a tree with the command branches refused a move");
            Assert.That(commands.Kind(person), Is.EqualTo(MobCommandKind.Move));
            Assert.That(commands.TakesCommands("SimpleHostileCompound"), Is.False,
                "a stock root without the command branches takes commands");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MobNotRunningNumobRefusesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var cfg = server.ResolveDependency<IConfigurationManager>();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            cfg.SetCVar(NumobCVars.NumobEnabled, false);
            try
            {
                var mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
                Assert.That(entMan.EnsureComponent<NumobComponent>(mob).Live, Is.False, "Precondition: numob is off for cows.");
                Assert.That(entMan.System<MobCommandSystem>().Command(mob, MobCommand.StandDown()), Is.False,
                    "a mob on its stock root, which has no command branches, took a command it can't follow");
            }
            finally
            {
                cfg.SetCVar(NumobCVars.NumobEnabled, true);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HoldMakesThePointHomeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid mob = default;
        EntityCoordinates point = default;

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            entMan.EnsureComponent<NumobComponent>(mob);
            point = new EntityCoordinates(map.MapUid, new Vector2(6f, 0f));
            Assert.That(entMan.System<MobCommandSystem>().Command(mob, MobCommand.Hold(point)));
            Assert.That(entMan.GetComponent<MobLeashComponent>(mob).Home, Is.Not.EqualTo(point), "Precondition: home is elsewhere.");
            entMan.System<SharedTransformSystem>().SetCoordinates(mob, point);
        });

        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.System<MobCommandSystem>().Kind(mob), Is.EqualTo(MobCommandKind.Hold),
                "a hold with no time ended once there");
            Assert.That(server.EntMan.GetComponent<MobLeashComponent>(mob).Home, Is.EqualTo(point),
                "the held point is not the mob's home, so a hard leash blinds it there");
        });

        await pair.CleanReturnAsync();
    }
}
