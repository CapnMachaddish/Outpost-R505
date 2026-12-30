#nullable enable
using System;
using Content.Server._WG.Dormancy;
using Content.Server.Explosion.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Dormancy;

/// <summary>A proximity trigger, whose next visual update sits at the end of time, wakes without overflowing.</summary>
[TestFixture]
[TestOf(typeof(WGSiteStashSystem))]
public sealed class ProximityTriggerPauseTest
{
    private const string Flasher = "PortableFlasher";

    [Test]
    public async Task ProximityTriggerWakes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stash = entMan.System<WGSiteStashSystem>();
        var map = await pair.CreateTestMap();

        EntityUid flasher = default;
        TriggerOnProximityComponent trigger = default!;
        await server.WaitPost(() =>
        {
            flasher = entMan.SpawnAttachedTo(Flasher, map.GridCoords);
            trigger = entMan.GetComponent<TriggerOnProximityComponent>(flasher);
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(trigger.NextVisualUpdate, Is.EqualTo(TimeSpan.MaxValue), "The trigger no longer parks its update at the end of time.");
            stash.Pause(new WGStashRegion(), flasher);
            Assert.That(entMan.GetComponent<MetaDataComponent>(flasher).EntityPaused, Is.True);
        });

        await server.WaitRunTicks(5);
        await server.WaitAssertion(() =>
        {
            Assert.DoesNotThrow(() => stash.WakeEntity(flasher));
            Assert.That(entMan.GetComponent<MetaDataComponent>(flasher).EntityPaused, Is.False);
            Assert.That(trigger.NextVisualUpdate, Is.GreaterThan(TimeSpan.FromDays(365)), "The update should still be far off.");
            entMan.DeleteEntity(flasher);
        });

        await pair.CleanReturnAsync();
    }
}
