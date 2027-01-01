#nullable enable
using Content.Server._WG.Numob;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// A grudge is a numob aggro claim that runs out, keeps the later of two ends, and a possessed mob takes no commands
/// and drops the one it had.
/// </summary>
[TestFixture]
[TestOf(typeof(MobAggroSystem))]
public sealed class NumobGrudgeTest
{
    private const string Mob = "MobCow";

    [Test]
    public async Task GrudgeRunsOutAndKeepsTheLaterEndTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        EntityUid mob = default, attacker = default, other = default;

        await server.WaitAssertion(() =>
        {
            var aggro = entMan.System<MobAggroSystem>();
            mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            attacker = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            other = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            Assert.That(aggro.HasAnyGrudge(mob), Is.False, "Precondition: no grudge yet.");
            aggro.Grudge(mob, attacker, timing.CurTime + TimeSpan.FromSeconds(0.5));
            // A shorter grudge never cuts a longer one short.
            aggro.Grudge(mob, other, timing.CurTime + TimeSpan.FromMinutes(5));
            aggro.Grudge(mob, other, timing.CurTime + TimeSpan.FromSeconds(0.5));
            Assert.That(aggro.HasGrudge(mob, attacker), Is.True);
            Assert.That(aggro.HasGrudge(mob, other), Is.True);
            Assert.That(aggro.HasAnyGrudge(mob), Is.True);
        });

        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            var aggro = entMan.System<MobAggroSystem>();
            Assert.That(aggro.HasGrudge(mob, attacker), Is.False, "the grudge did not run out");
            Assert.That(aggro.HasGrudge(mob, other), Is.True, "a shorter grudge cut a longer one short");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PossessedMobTakesNoCommandsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var commands = entMan.System<MobCommandSystem>();
            var minds = entMan.System<SharedMindSystem>();
            var mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            entMan.EnsureComponent<NumobComponent>(mob);

            Assert.That(commands.Command(mob, MobCommand.StandDown(issuer: "test")), Is.True, "Precondition: the mob takes commands.");
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind.Owner, mob);

            Assert.That(commands.Kind(mob), Is.EqualTo(MobCommandKind.None), "possession kept the command");
            Assert.That(commands.CanCommand(mob), Is.False, "a possessed mob still takes commands");
            Assert.That(commands.Command(mob, MobCommand.StandDown(issuer: "test")), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
