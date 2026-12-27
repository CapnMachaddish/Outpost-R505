#nullable enable
using System;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.GroundCover;
using Content.Server._WG.HeldBreath;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Shared._WG.Warmth;
using Content.Shared.Atmos;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.HeldBreath;

/// <summary>A held breath keeps a body going without air for its time, and is refilled by water or by good air.</summary>
[TestFixture]
[TestOf(typeof(WGHeldBreathSystem))]
public sealed class HeldBreathTest
{
    [Test]
    public async Task FullGillsLastTheirTimeAndLeaveTheBodyDry()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var held = entMan.System<WGHeldBreathSystem>();
        var (shark, human) = await SpawnWithoutOxygen(pair, "MobFeroxi", "MobHuman");
        var breath = entMan.GetComponent<WGHeldBreathComponent>(shark);

        await server.WaitAssertion(() =>
        {
            Assert.That(breath.ActionEntity, Is.Not.Null);
            Assert.That(held.TryHold((shark, breath)), Is.False, "dry gills were closed");
            entMan.EnsureComponent<WGWarmthComponent>(shark).Wetness = 1f;
            Assert.That(held.TryHold((shark, breath)), Is.True);
            Assert.That(held.IsHolding(shark), Is.True);
            Assert.That(held.TimeLeft(shark).TotalSeconds, Is.EqualTo(60).Within(0.1));
        });
        await pair.RunSeconds(20);

        await server.WaitAssertion(() =>
        {
            Assert.That(Suffocation(entMan, human), Is.Positive, "the room has air to breathe after all");
            Assert.That(Suffocation(entMan, shark), Is.Zero);
            Assert.That(entMan.GetComponent<WGWarmthComponent>(shark).Wetness, Is.InRange(0.01f, 0.8f), "the water isn't used up");

            var now = server.ResolveDependency<IGameTiming>().CurTime;
            breath.EmptyAt = now;
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(held.IsHolding(shark), Is.False, "it went on past its time");
            var warmth = entMan.GetComponent<WGWarmthComponent>(shark);
            Assert.That(warmth.Wetness, Is.Zero, "it isn't dry");
            warmth.Wetness = 1f;
            Assert.That(held.TryHold((shark, breath)), Is.False, "there is no wait between two uses");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FallingAsleepEndsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var held = entMan.System<WGHeldBreathSystem>();
        var (shark, _) = await SpawnWithoutOxygen(pair, "MobFeroxi", "MobHuman");

        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<WGWarmthComponent>(shark).Wetness = 1f;
            Assert.That(held.TryHold((shark, entMan.GetComponent<WGHeldBreathComponent>(shark))), Is.True);
            Assert.That(entMan.System<SleepingSystem>().TrySleeping(shark), Is.True);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() => Assert.That(held.IsHolding(shark), Is.False));
        await pair.CleanReturnAsync();
    }

    /// <summary>The way a race without gills would use it: the store comes back only from good air.</summary>
    [Test]
    public async Task GoodAirRefillsAStoredBreath()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var held = entMan.System<WGHeldBreathSystem>();
        var map = await pair.CreateTestMap();
        EntityUid human = default;
        WGHeldBreathComponent breath = default!;

        await server.WaitAssertion(() =>
        {
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));
            human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            breath = entMan.AddComponent<WGHeldBreathComponent>(human);
            breath.NeededShare = 1f;
            breath.RefillRate = 3f;
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(held.TryHold((human, breath)), Is.True);
            held.Spend((human, breath), TimeSpan.FromSeconds(40));
            held.Release((human, breath));
            Assert.That(breath.Store, Is.EqualTo(20f).Within(0.5f), "letting go lost what was left");
            Assert.That(held.TryHold((human, breath)), Is.False, "it began without a full breath");
        });
        await pair.RunSeconds(20);

        await server.WaitAssertion(() =>
        {
            Assert.That(breath.Store, Is.EqualTo(60f).Within(0.01f), "good air didn't refill it");
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, Nitrogen());
            breath.Store = 0f;
        });
        await pair.RunSeconds(8);

        await server.WaitAssertion(() => Assert.That(breath.Store, Is.LessThan(1f), "bad air refilled it"));
        await pair.CleanReturnAsync();
    }

    private static float Suffocation(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<DamageableComponent>(uid).Damage.DamageDict.TryGetValue("Asphyxiation", out var damage) ? damage.Float() : 0f;
    }

    private static async Task<(EntityUid First, EntityUid Second)> SpawnWithoutOxygen(TestPair pair, string first, string second)
    {
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid one = default, two = default;
        await pair.Server.WaitAssertion(() =>
        {
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, Nitrogen());
            one = entMan.SpawnAttachedTo(first, map.GridCoords);
            two = entMan.SpawnAttachedTo(second, map.GridCoords);
            Assert.That(entMan.HasComponent<RespiratorComponent>(one), Is.True);
        });
        return (one, two);
    }

    private static GasMixture Nitrogen()
    {
        var air = new GasMixture(Atmospherics.CellVolume) { Temperature = 293f };
        air.AdjustMoles(Gas.Nitrogen, Atmospherics.OxygenMolesStandard + Atmospherics.NitrogenMolesStandard);
        return air;
    }
}
