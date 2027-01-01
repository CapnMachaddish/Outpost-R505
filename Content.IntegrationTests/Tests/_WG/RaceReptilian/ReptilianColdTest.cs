#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._Mono.Temperature.Components;
using Content.Server._WG.RaceReptilian;
using Content.Server.Speech;
using Content.Server.Temperature.Components;
using Content.Shared.Examine;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceReptilian;

/// <summary>Room air only slows a lizard; under 17 degrees its speech drags and others can see it.</summary>
[TestFixture]
[TestOf(typeof(WGColdBloodedSystem))]
public sealed class ReptilianColdTest : WolfmedGameTest
{
    /// <summary>Where a lizard's body settles in ordinary station air (ReptilianColdSlowdownTest).</summary>
    private const float RoomBody = 294f;

    private const string ColdSign = "sluggish from the cold";

    [Test]
    public async Task OnlyProperColdShows()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var lizard = SEntMan.SpawnAttachedTo("MobReptilian", map.GridCoords);
            var temperature = SEntMan.GetComponent<TemperatureComponent>(lizard);
            const string line = "I need somewhere warm, please.";

            temperature.CurrentTemperature = RoomBody;
            Assert.Multiple(() =>
            {
                Assert.That(Say(lizard, line), Does.Not.Contain("waaarm"), "room air made the lizard's speech drag.");
                Assert.That(Look(lizard), Does.Not.Contain(ColdSign), "room air showed on the lizard.");
            });

            temperature.CurrentTemperature = 288f;
            Assert.Multiple(() =>
            {
                Assert.That(Say(lizard, line), Does.Contain("waaarm... "), "a cold lizard spoke at full speed.");
                Assert.That(Look(lizard), Does.Contain(ColdSign), "nobody could see that the lizard was cold.");
            });

            var mask = SEntMan.SpawnAttachedTo("ClothingMaskGas", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(lizard, mask, "mask", silent: true, force: true), Is.True);
            Assert.That(SEntMan.System<WGReptilianLookSystem>().ShowsFace(lizard), Is.False, "Precondition: the mask hides nothing.");
            Assert.That(Look(lizard), Does.Not.Contain(ColdSign), "the cold gave away a lizard in a mask.");
        });
    }

    [Test]
    public async Task WoozyStageStartsAtSeventeenDegrees()
    {
        await Server.WaitAssertion(() =>
        {
            var lizard = SProtoMan.Index<EntityPrototype>("MobReptilian");
            Assert.That(lizard.TryComp<TemperatureStatusEffectsComponent>(out var effects, SEntMan.ComponentFactory), Is.True);
            Assert.That(lizard.TryComp<WGColdBloodedComponent>(out var cold, SEntMan.ComponentFactory), Is.True);

            var stages = effects!.TemperatureEffects.Select(e => e.MaximumTemperature).Where(t => t < float.MaxValue).ToList();
            Assert.That(stages, Is.EqualTo(new[] { 290f, 285f }), "woozy from 17 degrees, drowsy from 12.");
            Assert.That(cold!.ShowsBelow, Is.EqualTo(stages[0]), "the signs of cold start with the woozy stage.");
        });
    }

    [Test]
    public void ShortWordsDoNotDrag()
    {
        Assert.That(WGColdBloodedSystem.Drag("I am so cold, help me"), Is.EqualTo("I am so cooold... heeelp me"));
    }

    private string Say(EntityUid body, string line)
    {
        var ev = new AccentGetEvent(body, line);
        SEntMan.EventBus.RaiseLocalEvent(body, ev, true);
        return ev.Message;
    }

    private string Look(EntityUid body)
    {
        return SEntMan.System<ExamineSystemShared>().GetExamineText(body, body).ToString();
    }
}
