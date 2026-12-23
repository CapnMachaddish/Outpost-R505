#nullable enable
using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Liquids;
using Content.Server._WG.RaceReptilian;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._WG.Farming;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.RaceReptilian;
using Content.Shared.Damage;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Temperature;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceReptilian;

/// <summary>Shedding waits an hour, takes the dirt off with the skin, heals nothing, and leaves one leather's worth.</summary>
[TestFixture]
[TestOf(typeof(WGShedSkinSystem))]
public sealed class ReptilianShedTest : WolfmedGameTest
{
    private WGShedSkinSystem Shed => SEntMan.System<WGShedSkinSystem>();

    [Test]
    public async Task ShedSkinTakesTheDirtAndHealsNothing()
    {
        var map = await CreateTestMap();
        EntityUid lizard = default, plain = default;
        var hurt = 0f;

        await Server.WaitAssertion(() =>
        {
            ReptilianTestFloor.Lay(SEntMan, map, 2);
            lizard = SEntMan.SpawnAttachedTo("MobReptilian", map.GridCoords);
            plain = SEntMan.SpawnAttachedTo("MobReptilian", map.GridCoords.Offset(new Vector2(-1f, 0f)));
            var shed = Ent(lizard);
            Assert.That((shed.Comp.ReadyAt - SGameTiming.CurTime).TotalMinutes, Is.InRange(59.9, 60.0));
            Assert.That(Shed.TryShed(shed), Is.False, "a new arrival's skin came off at once.");

            shed.Comp.ReadyAt = SGameTiming.CurTime;
            shed.Comp.ShedTime = TimeSpan.FromSeconds(2);
            SEntMan.System<WGCoatingSystem>().Stain(lizard, Color.Red, WGFinish.Blood, 1f);
            Assert.That(SEntMan.GetComponent<WGCoatingComponent>(lizard).Own.Coverage, Is.GreaterThan(0f), "Precondition: no stain.");
            hurt = SEntMan.GetComponent<DamageableComponent>(lizard).TotalDamage.Float();
            Assert.That(Shed.TryShed(shed), Is.True);
        });
        await RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityQuery<WGHangableSkinComponent>().Count(), Is.EqualTo(1), "no skin came off.");
            var tint = SEntMan.EntityQuery<WGSkinTintComponent>().Single();
            var colour = SEntMan.GetComponent<HumanoidAppearanceComponent>(lizard).SkinColor;
            Assert.Multiple(() =>
            {
                Assert.That(tint.Color.WithAlpha(1f), Is.EqualTo(colour.WithAlpha(1f)));
                Assert.That(SEntMan.TryGetComponent(lizard, out WGCoatingComponent? coat) && coat.Own.Coverage > 0f, Is.False,
                    "the blood stayed on the new skin.");
                Assert.That(SEntMan.GetComponent<DamageableComponent>(lizard).TotalDamage.Float(), Is.GreaterThanOrEqualTo(hurt - 0.01f));
                Assert.That(Cooling(lizard) / Cooling(plain), Is.EqualTo(1.25f).Within(0.01f), "the new skin doesn't lose heat faster.");
                Assert.That(Shed.TryShed(Ent(lizard)), Is.False, "it shed twice in a row.");
            });

            SEntMan.GetComponent<WGFreshSkinComponent>(lizard).EndsAt = SGameTiming.CurTime;
        });
        await RunSeconds(6);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<WGFreshSkinComponent>(lizard), Is.False, "the new skin never firmed up."));
    }

    [Test]
    public async Task HungSkinKeepsItsColour()
    {
        var map = await CreateTestMap();
        EntityUid human = default;
        var colour = Color.FromHex("#336633cc");

        await Server.WaitAssertion(() =>
        {
            ReptilianTestFloor.Lay(SEntMan, map, 2);
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var hung = SEntMan.SpawnAttachedTo("WGShedSkinHung", map.GridCoords);
            SEntMan.GetComponent<WGSkinTintComponent>(hung).Color = colour;
            Assert.That(SEntMan.HasComponent<ShipRepairableComponent>(hung), Is.False, "a ship repair would make a second skin.");
            // Two hands reach for it at once.
            SEntMan.EventBus.RaiseLocalEvent(hung, new InteractHandEvent(human, hung), true);
            SEntMan.EventBus.RaiseLocalEvent(hung, new InteractHandEvent(human, hung), true);
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityQuery<WGHungSkinComponent>(), Is.Empty, "the skin stayed on the wall.");
            Assert.That(SEntMan.EntityQuery<WGHangableSkinComponent>().Count(), Is.EqualTo(1), "it didn't come down as one skin.");
            Assert.That(SEntMan.EntityQuery<WGSkinTintComponent>().Single().Color, Is.EqualTo(colour));
        });
    }

    [Test]
    public async Task OneSkinMakesOneLeather()
    {
        await Server.WaitAssertion(() =>
        {
            var recipes = SProtoMan.EnumeratePrototypes<WGProcessRecipePrototype>()
                .Where(r => r.Inputs.Any(i => i.Id == "WGShedSkin"))
                .ToList();
            Assert.That(recipes, Has.Count.EqualTo(1));
            Assert.That(recipes[0].Outputs.Select(o => (o.Id.Id, o.Count)), Is.EqualTo(new[] { ("WGLeather", 1) }));
        });
    }

    private float Cooling(EntityUid body)
    {
        var ev = new ModifyChangedTemperatureEvent(-100f);
        SEntMan.EventBus.RaiseLocalEvent(body, ev);
        return ev.TemperatureDelta;
    }

    private Entity<WGShedSkinComponent> Ent(EntityUid lizard)
    {
        return (lizard, SEntMan.GetComponent<WGShedSkinComponent>(lizard));
    }
}
