#nullable enable
using System.Linq;
using Content.Server._WG.Wolfmed.Life;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>Faint of Heart: 15 unbroken seconds down with pain stop the heart, and relief in time does not.</summary>
[TestFixture]
[TestOf(typeof(WolfmedFaintHeartSystem))]
public sealed class WolfmedFaintHeartTest : WolfmedGameTest
{
    private static readonly ProtoId<TraitPrototype> Trait = "WGFaintOfHeart";

    [Test]
    public async Task PainStopsTheHeartTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var pain = SEntMan.System<PainSystem>();
            var hearts = SEntMan.System<WolfmedFaintHeartSystem>();
            var life = SEntMan.System<WolfmedLifeSystem>();
            var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            SEntMan.AddComponents(body, SProtoMan.Index(Trait).Components, false);
            var weak = new Entity<WolfmedFaintHeartComponent>(body, SEntMan.GetComponent<WolfmedFaintHeartComponent>(body));
            var torso = SEntMan.System<SharedBodySystem>().GetBodyChildren(body)
                .First(part => part.Component.PartType == BodyPartType.Torso).Id;

            hearts.Tick(weak, 60f);
            Assert.That(life.InArrest(body), Is.False, "a body on its feet had its heart stopped.");

            // 0.95 x the 135 soft cap: Downed by pain.
            pain.SetPain(torso, FixedPoint2.New(129));
            Assert.That(SEntMan.GetComponent<WolfmedConsciousnessComponent>(body).State, Is.EqualTo(WolfmedConsciousness.Downed));
            hearts.Tick(weak, 14f);
            Assert.That(life.InArrest(body), Is.False, "the heart stopped early.");

            hearts.Tick(weak, 1f);
            Assert.That(life.InArrest(body), Is.True, "15 seconds down with pain left the heart beating.");
        });
    }
}
