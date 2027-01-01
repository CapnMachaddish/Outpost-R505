#nullable enable
using System;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._Mono.Temperature.Components;
using Content.Server._WG.RaceReptilian;
using Content.Server.Temperature.Components;
using Content.Shared._WG.Warmth;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Standing;
using Content.Shared.Temperature;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceReptilian;

/// <summary>Basking takes real heat and a minute lying still, halves the heat lost, lasts longer in company and ends in water.</summary>
[TestFixture]
[TestOf(typeof(WGBaskSystem))]
public sealed class ReptilianBaskTest : WolfmedGameTest
{
    private WGBaskSystem Bask => SEntMan.System<WGBaskSystem>();

    [Test]
    public async Task BaskingNeedsHeatAndLyingDown()
    {
        var map = await CreateTestMap();
        EntityUid lizard = default, fire = default;

        await Server.WaitAssertion(() =>
        {
            ReptilianTestFloor.Lay(SEntMan, map, 3);
            lizard = Lizard(map.GridCoords);
            var ent = Ent(lizard);
            Assert.That(Bask.TryBask(ent), Is.False, "a standing lizard basked.");

            LieDown(lizard);
            Assert.That(Bask.TryBask(ent), Is.False, "a lizard basked with nothing warm near.");

            fire = Fire(map.GridCoords);
            Assert.That(Bask.TryBask(ent), Is.True, "a lizard lying by a fire couldn't bask.");
        });

        await RunSeconds(1);
        await Server.WaitPost(() => SEntMan.DeleteEntity(fire));
        await RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGBaskingComponent>(lizard), Is.False, "the lizard basked on without a fire.");
            Assert.That(SEntMan.HasComponent<WGBaskedComponent>(lizard), Is.False, "a fire that went out still warmed the lizard through.");
        });
    }

    [Test]
    public async Task BaskedLizardCoolsHalfAsFastUntilSoaked()
    {
        var map = await CreateTestMap();
        EntityUid lizard = default, plain = default;

        await Server.WaitAssertion(() =>
        {
            ReptilianTestFloor.Lay(SEntMan, map, 3);
            Fire(map.GridCoords);
            lizard = Lizard(map.GridCoords);
            plain = Lizard(map.GridCoords.Offset(new Vector2(0f, -1f)));
            LieDown(lizard);
            Assert.That(Bask.TryBask(Ent(lizard)), Is.True);
        });
        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent(lizard, out WGBaskedComponent? basked), Is.True, "the lizard was never warmed through.");
            var left = basked!.EndsAt - SGameTiming.CurTime;
            Assert.That(left.TotalMinutes, Is.InRange(14.8, 15.0), "a lizard who basked alone keeps the warmth for 15 minutes.");

            Assert.Multiple(() =>
            {
                Assert.That(Change(lizard, -100f, 295f) / Change(plain, -100f, 295f), Is.EqualTo(0.5f).Within(0.01f), "cooling was not halved.");
                Assert.That(Change(lizard, 100f, 295f), Is.EqualTo(Change(plain, 100f, 295f)), "basking changed how the body warms.");
                Assert.That(Change(lizard, -100f, 330f), Is.EqualTo(Change(plain, -100f, 330f)), "basking held a hot body hot, and with it the speed boost.");
            });

            SEntMan.EnsureComponent<WGWarmthComponent>(lizard).Wetness = 1f;
        });
        await RunSeconds(3);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<WGBaskedComponent>(lizard), Is.False, "a soaked lizard kept the warmth."));
    }

    [Test]
    public async Task CompanyMakesItLast()
    {
        var map = await CreateTestMap();
        EntityUid first = default, second = default;

        await Server.WaitAssertion(() =>
        {
            ReptilianTestFloor.Lay(SEntMan, map, 3);
            Fire(map.GridCoords);
            first = Lizard(map.GridCoords);
            second = Lizard(map.GridCoords.Offset(new Vector2(0f, -1f)));
            foreach (var lizard in new[] { first, second })
            {
                LieDown(lizard);
                Assert.That(Bask.TryBask(Ent(lizard)), Is.True);
            }
        });
        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            foreach (var lizard in new[] { first, second })
            {
                Assert.That(SEntMan.TryGetComponent(lizard, out WGBaskedComponent? basked), Is.True);
                Assert.That((basked!.EndsAt - SGameTiming.CurTime).TotalMinutes, Is.InRange(17.8, 18.0), "company adds three minutes.");
            }
        });
    }

    [Test]
    public async Task PassingCompanyAddsNothing()
    {
        var map = await CreateTestMap();
        EntityUid first = default;

        await Server.WaitAssertion(() =>
        {
            ReptilianTestFloor.Lay(SEntMan, map, 3);
            Fire(map.GridCoords);
            first = Lizard(map.GridCoords);
            var second = Lizard(map.GridCoords.Offset(new Vector2(0f, -1f)));
            LieDown(first);
            LieDown(second);
            Assert.That(Bask.TryBask(Ent(first)), Is.True);
            Assert.That(Bask.TryBask(Ent(second)), Is.True);
            Assert.That(Bask.TryBask(Ent(second)), Is.False, "asking again didn't stop the bask.");
        });
        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent(first, out WGBaskedComponent? basked), Is.True);
            Assert.That((basked!.EndsAt - SGameTiming.CurTime).TotalMinutes, Is.LessThan(15.0), "a lizard that got up at once counted as company.");
        });
    }

    [Test]
    public async Task OnlyAFireOnTheGroundInSightCounts()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            ReptilianTestFloor.Lay(SEntMan, map, 3);
            var lizard = Lizard(map.GridCoords);
            LieDown(lizard);
            var hands = SEntMan.System<SharedHandsSystem>();
            var torch = SEntMan.SpawnAttachedTo("Crowbar", map.GridCoords);
            SEntMan.EnsureComponent<EntityRadiusHeaterComponent>(torch);

            Assert.That(hands.TryPickupAnyHand(lizard, torch, checkActionBlocker: false), Is.True, "Precondition: nothing in hand.");
            Assert.That(Bask.HasHeat(Ent(lizard)), Is.False, "a flame in the lizard's own hand counted.");
            Assert.That(hands.TryDrop(lizard, torch, checkActionBlocker: false), Is.True);
            Assert.That(Bask.HasHeat(Ent(lizard)), Is.True, "a flame on the ground didn't count.");
            SEntMan.DeleteEntity(torch);

            Fire(map.GridCoords);
            Assert.That(Bask.HasHeat(Ent(lizard)), Is.True);
            SEntMan.SpawnAttachedTo("WallSolid", map.GridCoords.Offset(new Vector2(1f, 0f)));
            SEntMan.SpawnAttachedTo("WallSolid", map.GridCoords.Offset(new Vector2(1f, -1f)));
            Assert.That(Bask.HasHeat(Ent(lizard)), Is.False, "a fire behind a wall counted.");
        });
    }

    [Test]
    public void OnlyTheStrongestSlowingCounts()
    {
        foreach (var (first, second) in new[] { (0.6f, 0.5f), (0.5f, 0.6f) })
        {
            var ev = new ModifyChangedTemperatureEvent(-100f);
            ev.SlowCooling(first);
            ev.SlowCooling(second);
            Assert.That(ev.TemperatureDelta, Is.EqualTo(-50f).Within(0.01f));
        }

        var warming = new ModifyChangedTemperatureEvent(100f);
        warming.SlowCooling(0.5f);
        Assert.That(warming.TemperatureDelta, Is.EqualTo(100f));
    }

    private EntityUid Lizard(EntityCoordinates at)
    {
        var lizard = SEntMan.SpawnAttachedTo("MobReptilian", at);
        SEntMan.GetComponent<WGBaskComponent>(lizard).BaskTime = TimeSpan.FromSeconds(4);
        return lizard;
    }

    /// <summary>A fire that never burns out, close enough to reach a body at <paramref name="at"/>.</summary>
    private EntityUid Fire(EntityCoordinates at)
    {
        return SEntMan.SpawnAttachedTo("LegionnaireBonfire", at.Offset(new Vector2(2f, 0f)));
    }

    private Entity<WGBaskComponent> Ent(EntityUid lizard)
    {
        return (lizard, SEntMan.GetComponent<WGBaskComponent>(lizard));
    }

    private void LieDown(EntityUid lizard)
    {
        Assert.That(SEntMan.System<StandingStateSystem>().Down(lizard, false), Is.True);
    }

    /// <summary>What a change of heat comes to for a body at a temperature.</summary>
    private float Change(EntityUid body, float heat, float temperature)
    {
        SEntMan.GetComponent<TemperatureComponent>(body).CurrentTemperature = temperature;
        var ev = new ModifyChangedTemperatureEvent(heat);
        SEntMan.EventBus.RaiseLocalEvent(body, ev);
        return ev.TemperatureDelta;
    }
}
