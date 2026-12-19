#nullable enable
using Content.Shared._WG.EnergyShield;
using Content.Shared._WG.Performance;
using Content.Shared.Teleportation.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>The stale-reference sweep drops networked references to deleted entities.</summary>
[TestFixture]
[TestOf(typeof(WGStaleRefSweepSystem))]
public sealed class WGStaleRefSweepTest
{
    [Test]
    public async Task DeletedReferencesAreCleared()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var holder = entMan.SpawnAttachedTo("Crowbar", map.GridCoords);
            var gone = entMan.SpawnAttachedTo("Crowbar", map.GridCoords);

            entMan.EnsureComponent<PortalTimeoutComponent>(holder).EnteredPortal = gone;
            var lockout = entMan.EnsureComponent<WGEnergyShieldLockoutComponent>(holder);
            lockout.Source = gone;
            lockout.Until = server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromMinutes(1);

            entMan.DeleteEntity(gone);
            entMan.System<WGStaleRefSweepSystem>().SweepNow();

            Assert.That(entMan.GetComponent<PortalTimeoutComponent>(holder).EnteredPortal, Is.Null, "A deleted portal is forgotten.");
            Assert.That(lockout.Source.IsValid(), Is.False, "A deleted emitter is forgotten.");
            Assert.That(entMan.HasComponent<WGEnergyShieldLockoutComponent>(holder), "A lockout still running stays.");

            entMan.DeleteEntity(holder);
        });

        await pair.CleanReturnAsync();
    }
}
