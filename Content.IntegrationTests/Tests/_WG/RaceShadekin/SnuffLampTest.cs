#nullable enable
using System;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceShadekin.SnuffLamp;
using Content.Server.Light.EntitySystems;
using Content.Server.Power.Components;
using Content.Shared._WG.RaceShadekin.SnuffLamp;
using Content.Shared.Interaction;
using Content.Shared.Light.Components;
using Content.Shared.Stealth.Components;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceShadekin;

/// <summary>A charge from the dark puts one plain wall lamp out, and the lamp always comes back.</summary>
[TestFixture]
[TestOf(typeof(WGSnuffLampSystem))]
public sealed class SnuffLampTest : WolfmedGameTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGSnuffTestLight
  components:
  - type: PointLight
    radius: 6
    energy: 20
";

    private WGSnuffLampSystem Snuff => SEntMan.System<WGSnuffLampSystem>();

    private bool Lit(EntityUid lamp) => SEntMan.GetComponent<PoweredLightComponent>(lamp).CurrentLit;

    /// <summary>A Shadekin with charges and the powered lamps, all in reach.</summary>
    private async Task<(Entity<WGSnuffLampComponent> Kin, EntityUid[] Lamps)> Room(params string[] lamps)
    {
        var map = await CreateTestMap();
        Entity<WGSnuffLampComponent> kin = default;
        var spawned = new EntityUid[lamps.Length];
        await Server.WaitPost(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobShadekin", map.GridCoords);
            kin = (body, SEntMan.GetComponent<WGSnuffLampComponent>(body));
            for (var i = 0; i < lamps.Length; i++)
            {
                spawned[i] = SEntMan.SpawnAttachedTo(lamps[i], map.GridCoords);
                SEntMan.GetComponent<ApcPowerReceiverComponent>(spawned[i]).NeedsPower = false;
                // Landing lights start switched off.
                SEntMan.System<PoweredLightSystem>().SetState(spawned[i], true);
            }
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            foreach (var lamp in spawned)
                Assert.That(Lit(lamp), Is.True, "the lamp never lit");
            kin.Comp!.Stored = kin.Comp!.ChargeTime * 3;
        });
        return (kin, spawned);
    }

    [Test]
    public async Task PutsOneLampOutForAWhile()
    {
        var (kin, lamps) = await Room("Poweredlight", "PoweredSmallLight");
        await Server.WaitAssertion(() => Assert.That(Snuff.TrySnuff(kin, lamps[0]), Is.True));
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(Lit(lamps[0]), Is.True, "it went out before the hand was on it long enough"));
        await RunSeconds(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Lit(lamps[0]), Is.False, "the lamp still burns");
            Assert.That(SEntMan.GetComponent<PoweredLightComponent>(lamps[0]).On, Is.True, "its switch was changed");
            Assert.That(WGSnuffLampSystem.Charges(kin.Comp!), Is.LessThan(3), "it was free");
            Assert.That(Snuff.TrySnuff(kin, lamps[1]), Is.False, "two lamps at a time");
            Assert.That(SEntMan.ComponentFactory.GetRegistration(typeof(WGSnuffedLampComponent)).Unsaved, Is.True, "a saved ship would keep it dark");
        });

        await RunSeconds(40);
        await Server.WaitAssertion(() => Assert.That(Lit(lamps[0]), Is.False, "it came back early"));
        await RunSeconds(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Lit(lamps[0]), Is.True, "the lamp never came back");
            Assert.That(SEntMan.HasComponent<WGSnuffedLampComponent>(lamps[0]), Is.False);
        });
    }

    [Test]
    public async Task ATouchLightsItAgain()
    {
        var (kin, lamps) = await Room("Poweredlight");
        await Server.WaitAssertion(() => Assert.That(Snuff.TrySnuff(kin, lamps[0]), Is.True));
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Lit(lamps[0]), Is.False);
            var touch = new InteractHandEvent(kin, lamps[0]);
            SEntMan.EventBus.RaiseLocalEvent(lamps[0], touch);
            Assert.That(touch.Handled, Is.True);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Lit(lamps[0]), Is.True, "the touch did nothing");
            Assert.That(SEntMan.System<PoweredLightSystem>().GetBulb(lamps[0]), Is.Not.Null,
                "the touch took the bulb out");
        });
    }

    /// <summary>A lamp I put out before and someone else has out now is theirs, not my one lamp.</summary>
    [Test]
    public async Task AnothersLampDoesntCount()
    {
        var (kin, lamps) = await Room("Poweredlight", "PoweredSmallLight");
        await Server.WaitAssertion(() => Assert.That(Snuff.TrySnuff(kin, lamps[0]), Is.True));
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Lit(lamps[0]), Is.False);
            SEntMan.EventBus.RaiseLocalEvent(lamps[0], new InteractHandEvent(kin, lamps[0]));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Lit(lamps[0]), Is.True, "Precondition: the lamp came back.");
            var other = SEntMan.SpawnAttachedTo("MobShadekin", SEntMan.GetComponent<TransformComponent>(kin).Coordinates);
            var snuff = SEntMan.GetComponent<WGSnuffLampComponent>(other);
            snuff.Stored = snuff.ChargeTime;
            Assert.That(Snuff.TrySnuff((other, snuff), lamps[0]), Is.True);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Lit(lamps[0]), Is.False);
            Assert.That(Snuff.TrySnuff(kin, lamps[1]), Is.True, "another's lamp counts as mine");
        });
    }

    [Test]
    public async Task RefusesOtherLightsAndCloaks()
    {
        var (kin, lamps) = await Room("Poweredlight", "GoonLightEmergency", "CMLandingLightYautja");
        await Server.WaitAssertion(() =>
        {
            Assert.That(Snuff.TrySnuff(kin, lamps[1]), Is.False, "put out an emergency light");
            Assert.That(Snuff.TrySnuff(kin, lamps[2]), Is.False, "put out a landing light");

            SEntMan.AddComponent<StealthComponent>(kin);
            Assert.That(Snuff.TrySnuff(kin, lamps[0]), Is.False, "put out a lamp under a cloak");
            SEntMan.RemoveComponent<StealthComponent>(kin);

            kin.Comp!.Stored = kin.Comp!.ChargeTime * 0.9;
            Assert.That(Snuff.TrySnuff(kin, lamps[0]), Is.False, "put out a lamp without a charge");
        });
    }

    [Test]
    public async Task DarkFillsAndLightDrains()
    {
        var map = await CreateTestMap();
        Entity<WGSnuffLampComponent> kin = default;
        await Server.WaitPost(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobShadekin", map.GridCoords);
            kin = (body, SEntMan.GetComponent<WGSnuffLampComponent>(body));
            Assert.That(kin.Comp!.ChargeTime, Is.EqualTo(TimeSpan.FromSeconds(60)));
            Assert.That(kin.Comp!.DrainTime, Is.EqualTo(TimeSpan.FromSeconds(30)));
            kin.Comp!.ChargeTime = TimeSpan.FromSeconds(4);
            kin.Comp!.DrainTime = TimeSpan.FromSeconds(2);
        });
        await RunSeconds(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(WGSnuffLampSystem.Charges(kin.Comp!), Is.EqualTo(3), "the dark didn't fill it to three");
            SEntMan.SpawnAttachedTo("WGSnuffTestLight", map.GridCoords);
        });
        await RunSeconds(10);
        await Server.WaitAssertion(() => Assert.That(WGSnuffLampSystem.Charges(kin.Comp!), Is.Zero, "bright light took nothing"));
    }

    [Test]
    public async Task EveryListedLampExists()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var lamp in new WGSnuffLampComponent().Lamps)
                {
                    Assert.That(SProtoMan.TryIndex<EntityPrototype>(lamp, out var prototype) &&
                                prototype.HasComp<PoweredLightComponent>(SEntMan.ComponentFactory), Is.True, lamp.Id);
                }
            });
        });
    }
}
