#nullable enable
using Content.Shared._NF.Interaction.Components;
using Content.Shared._WG.EnergyShield;
using Content.Shared._WG.Performance;
using Content.Shared._WG.Xenonids.Leap;
using Content.Shared._WG.Xenonids.Parasite;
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

            var leap = entMan.EnsureComponent<XenoLeapComponent>(holder);
            var parasite = entMan.SpawnAttachedTo("CMXenoParasite", map.GridCoords);
            var parasiteComp = entMan.GetComponent<XenoParasiteComponent>(parasite);
            var removeable = entMan.EnsureComponent<HandPlaceholderRemoveableComponent>(holder);
#pragma warning disable RA0002
            leap.LastHit = gone;
            parasiteComp.InfectedVictim = gone;
            removeable.Placeholder = gone;
#pragma warning restore RA0002

            entMan.DeleteEntity(gone);
            entMan.System<WGStaleRefSweepSystem>().SweepNow();

            Assert.That(entMan.GetComponent<PortalTimeoutComponent>(holder).EnteredPortal, Is.Null, "A deleted portal is forgotten.");
            Assert.That(lockout.Source.IsValid(), Is.False, "A deleted emitter is forgotten.");
            Assert.That(entMan.HasComponent<WGEnergyShieldLockoutComponent>(holder), "A lockout still running stays.");

            Assert.That(leap.LastHit, Is.Null, "A deleted leap target is forgotten.");
            Assert.That(parasiteComp.InfectedVictim, Is.Null, "A deleted host is forgotten.");
            Assert.That(removeable.Placeholder, Is.EqualTo(EntityUid.Invalid), "A deleted hand placeholder is forgotten.");

            entMan.DeleteEntity(parasite);
            entMan.DeleteEntity(holder);
        });

        await pair.CleanReturnAsync();
    }
}
