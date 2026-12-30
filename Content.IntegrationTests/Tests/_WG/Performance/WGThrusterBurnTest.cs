#nullable enable
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Damage;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>A thruster is visited only while something is in its flame, and burns that once per cooldown however long it was left alone.</summary>
[TestFixture]
[TestOf(typeof(ThrusterSystem))]
public sealed class WGThrusterBurnTest
{
    [Test]
    public async Task BurnsWhatIsInItsFlameOncePerCooldown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var system = server.System<ThrusterSystem>();
        var map = await pair.CreateTestMap();
        var thruster = EntityUid.Invalid;
        var victim = EntityUid.Invalid;
        ThrusterComponent comp = default!;

        await server.WaitPost(() =>
        {
            thruster = entMan.SpawnAttachedTo("Thruster", map.GridCoords);
            victim = entMan.SpawnAttachedTo("WallSolid", map.GridCoords);
            comp = entMan.GetComponent<ThrusterComponent>(thruster);
        });

        // Long enough left alone to fall several burns behind.
        await pair.RunSeconds((float) comp.FireCooldown.TotalSeconds * 4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.WGIsBurning(thruster), Is.False, "A thruster with nothing in its flame was visited.");
            Assert.That(comp.Damage, Is.Not.Null);
#pragma warning disable RA0002
            comp.Firing = true;
            comp.Colliding.Add(victim);
#pragma warning restore RA0002
            system.WGStartBurning((thruster, comp));
            Assert.That(system.WGIsBurning(thruster));
            Assert.That(comp.NextFire, Is.InRange(server.Timing.CurTime, server.Timing.CurTime + comp.FireCooldown),
                "The next burn should be within a cooldown, not overdue.");
        });

        await pair.RunSeconds((float) comp.FireCooldown.TotalSeconds * 1.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DamageableComponent>(victim).TotalDamage.Float(), Is.GreaterThan(0f), "Nothing was burned.");
            Assert.That(comp.NextFire, Is.GreaterThan(server.Timing.CurTime));
#pragma warning disable RA0002
            comp.Colliding.Clear();
#pragma warning restore RA0002
        });

        await pair.RunTicksSync(2);
        await server.WaitAssertion(() => Assert.That(system.WGIsBurning(thruster), Is.False, "A thruster was visited after its flame emptied."));
        await pair.CleanReturnAsync();
    }
}
