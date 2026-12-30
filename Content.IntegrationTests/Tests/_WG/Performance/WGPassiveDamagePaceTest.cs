#nullable enable
using System;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>Passive damage looked at every third tick lands as often as it did when looked at on every one.</summary>
[TestFixture]
[TestOf(typeof(PassiveDamageSystem))]
public sealed class WGPassiveDamagePaceTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGPassiveDamagePaceTarget
  components:
  - type: Damageable
    damageContainer: Biological
  - type: MobState
  - type: PassiveDamage
    allowedStates: [Alive]
    damageCap: 0
    damage:
      types:
        Blunt: 1
";

    [Test]
    public async Task KeepsTheOldSchedule()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var targets = new EntityUid[3];
        var ticks = 40 * server.Timing.TickRate;

        // One is spawned on each of three ticks in a row, so each lies differently to the ticks that are looked at.
        for (var i = 0; i < targets.Length; i++)
        {
            await server.WaitPost(() => targets[i] = entMan.SpawnAttachedTo("WGPassiveDamagePaceTarget", map.GridCoords));
            await server.WaitRunTicks(1);
        }

        await server.WaitRunTicks(ticks);
        await server.WaitAssertion(() =>
        {
            var expected = OldHits(server.Timing.TickPeriod, ticks);
            foreach (var target in targets)
            {
                Assert.That(Hits(target), Is.EqualTo(expected).Within(1), "Passive damage lands at another pace.");
            }
        });

        await pair.CleanReturnAsync();
        return;

        int Hits(EntityUid uid) => entMan.GetComponent<DamageableComponent>(uid).TotalDamage.Int();
    }

    /// <summary>One that comes due long late is hurt once and then keeps to the second, with nothing to catch up on.</summary>
    [Test]
    public async Task AnOverdueTurnIsNotMadeUpFor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid target = default;

        await server.WaitPost(() =>
        {
            target = entMan.SpawnAttachedTo("WGPassiveDamagePaceTarget", map.GridCoords);
            entMan.GetComponent<PassiveDamageComponent>(target).NextDamage = server.Timing.CurTime - TimeSpan.FromSeconds(10);
        });

        await server.WaitRunTicks(4);
        await server.WaitAssertion(() => Assert.That(Hits(), Is.EqualTo(1), "An overdue turn did not come at once."));
        await server.WaitRunTicks(server.Timing.TickRate / 2);
        await server.WaitAssertion(() => Assert.That(Hits(), Is.EqualTo(1), "The turns that were missed are being made up for."));
        await server.WaitRunTicks(server.Timing.TickRate);
        await server.WaitAssertion(() => Assert.That(Hits(), Is.EqualTo(2), "The next turn did not come a second later."));
        await pair.CleanReturnAsync();
        return;

        int Hits() => entMan.GetComponent<DamageableComponent>(target).TotalDamage.Int();
    }

    /// <summary>Upstream's rule on every tick: due once the time is reached, then again a second from that tick.</summary>
    private static int OldHits(TimeSpan tick, int ticks)
    {
        var hits = 0;
        var next = TimeSpan.FromSeconds(1);
        for (var i = 1; i <= ticks; i++)
        {
            var now = tick * i;
            if (next > now)
                continue;

            hits++;
            next = now + TimeSpan.FromSeconds(1);
        }

        return hits;
    }
}
