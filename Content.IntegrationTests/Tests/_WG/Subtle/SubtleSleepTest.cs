using Content.Server._WG.Subtle;
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Sleep;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Puppet;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Subtle;

/// <summary>Subtle works while asleep or knocked out, but not in crit (#1538).</summary>
[TestFixture]
[TestOf(typeof(SubtleSystem))]
public sealed class SubtleSleepTest
{
    /// <summary>Check emote permissions in the same tick as sleep, before simulation can wake the mob.</summary>
    private static EntityUid SpawnSleepingHuman(IEntityManager entMan, EntityCoordinates coordinates)
    {
        var mob = entMan.SpawnAttachedTo("MobHuman", coordinates);
        Assert.That(entMan.System<SleepingSystem>().TrySleeping(mob), Is.True, "The mob didn't fall asleep.");
        Assert.That(entMan.HasComponent<SleepingComponent>(mob), Is.True);
        return mob;
    }

    [Test]
    public async Task SubtleWorksAsleepButNotInCrit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var mob = SpawnSleepingHuman(entMan, map.GridCoords);
            var subtle = entMan.System<SubtleSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(entMan.System<ActionBlockerSystem>().CanEmote(mob), Is.False, "Sleep no longer blocks emotes.");
                Assert.That(subtle.CanSubtle(mob), Is.True, "A sleeping body should be able to Subtle.");
            });

            entMan.System<MobStateSystem>().ChangeMobState(mob, MobState.Critical);
            Assert.That(subtle.CanSubtle(mob), Is.False, "A body in crit shouldn't be able to Subtle.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Sleep lifts only its own emote block: a sleeping body that something else also gags can't Subtle.</summary>
    [Test]
    public async Task SubtleAsleepKeepsOtherEmoteBlocks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var mob = SpawnSleepingHuman(entMan, map.GridCoords);
            var subtle = entMan.System<SubtleSystem>();
            Assert.That(subtle.CanSubtle(mob), Is.True, "A sleeping body should be able to Subtle.");

            entMan.EnsureComponent<VentriloquistPuppetComponent>(mob);
            Assert.That(subtle.CanSubtle(mob), Is.False, "A sleeping puppet shouldn't be able to Subtle.");
        });

        await pair.CleanReturnAsync();
    }
}
