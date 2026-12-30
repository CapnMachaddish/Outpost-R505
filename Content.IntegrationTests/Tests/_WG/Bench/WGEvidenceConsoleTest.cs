#nullable enable
using System.Numerics;
using Content.Server._WG.Bench;
using Content.Shared.Contraband;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Bench;

/// <summary>The evidence console pays for smuggling crates and nothing else a judge might leave there, below what the crates cost.</summary>
[TestFixture]
[TestOf(typeof(WGEvidenceConsoleSystem))]
public sealed class WGEvidenceConsoleTest
{
    [Test]
    public async Task ConsolePaysForCratesOnly()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var coords = new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 0.5f));
        EntityUid crate = default, gun = default, judge = default;
        Entity<WGEvidenceConsoleComponent> console = default;

        await server.WaitAssertion(() =>
        {
            var evidence = em.System<WGEvidenceConsoleSystem>();
            var uid = em.SpawnAttachedTo("WGComputerEvidence", coords);
            console = (uid, em.GetComponent<WGEvidenceConsoleComponent>(uid));
            judge = em.SpawnAttachedTo("MobHuman", coords);
            gun = em.SpawnAttachedTo("WeaponRifleAk", coords);
            em.EnsureComponent<ContrabandComponent>(gun).TurnInValues[console.Comp.Rate] = 100;
            Assert.That(evidence.Appraise(console).Pay, Is.Zero, "Faction gear is the exchange's business, not the court's.");

            crate = em.SpawnAttachedTo("WGTradeGoodContraband", coords);
            Assert.That(evidence.HandIn(console, judge), Is.EqualTo(7500), "15 credits at the exchange is 7,500 thalers here.");
            Assert.That(em.EntityExists(crate), Is.False, "The crate stayed out of evidence.");

            // The same tick, from the same judge and from another.
            var other = em.SpawnAttachedTo("MobHuman", coords);
            Assert.That(evidence.HandIn(console, judge), Is.Zero, "A crate was paid for twice in one tick.");
            Assert.That(evidence.HandIn(console, other), Is.Zero, "Two judges were paid for one crate.");
            Assert.That(em.EntityExists(gun), Is.True);
            foreach (var id in console.Comp.Crates)
                Assert.That(server.ProtoMan.HasIndex<EntityPrototype>(id), id.Id);
        });

        await pair.CleanReturnAsync();
    }
}
