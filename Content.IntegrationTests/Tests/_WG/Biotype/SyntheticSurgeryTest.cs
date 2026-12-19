#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._Shitmed.Medical.Surgery;
using Content.Server._WG.Biotype;
using Content.Server.Chat.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Emoting;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Biotype;

/// <summary>A synthetic patient stays silent under the knife (#821) but still takes the step's pain.</summary>
[TestFixture]
[TestOf(typeof(SurgerySystem))]
public sealed class SyntheticSurgeryTest : WolfmedGameTest
{
    private const string StepProto = "WGSyntheticSurgeryTestStep";
    private const string Scream = "Scream";

    // A bare step with the shipped steps' scream and pain effects and nothing else.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGSyntheticSurgeryTestStep
  categories: [ HideSpawnMenu ]
  components:
  - type: SurgeryStepEmoteEffect
  - type: WolfmedSurgeryPainEffect
    amount: 12
";

    /// <summary>An organic patient screams at a step, a synthetic one doesn't; both take its pain.</summary>
    [Test]
    public async Task SyntheticPatientStaysSilentTest()
    {
        await OverrideCVar(Side.Server, WolfmedCVars.PainScale, 1f);
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var biotypes = SEntMan.System<WGBiotypeSystem>();
            var organic = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var synthetic = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(synthetic,
                HumanoidCharacterProfile.RandomWithSpecies("Human").WithBiotype(WGBiotype.Synthetic));

            Assert.Multiple(() =>
            {
                Assert.That(biotypes.GetBiotype(organic), Is.EqualTo(WGBiotype.Organic));
                Assert.That(biotypes.GetBiotype(synthetic), Is.EqualTo(WGBiotype.Synthetic));
            });

            var (organicScreamed, organicPain) = Operate(organic, map.GridCoords);
            var (syntheticScreamed, syntheticPain) = Operate(synthetic, map.GridCoords);

            Assert.Multiple(() =>
            {
                Assert.That(organicScreamed, Is.True, "An organic patient didn't scream under the knife.");
                Assert.That(syntheticScreamed, Is.False, "A synthetic patient screamed under the knife.");
                Assert.That(organicPain, Is.GreaterThan(FixedPoint2.Zero), "The step put no pain on the organic patient.");
                Assert.That(syntheticPain, Is.GreaterThan(FixedPoint2.Zero), "The step put no pain on the synthetic patient.");
            });

            // Control: the same scream outside surgery goes through, so the silence above is the surgery gate's.
            SEntMan.System<ChatSystem>().TryEmoteWithChat(synthetic, Scream);
            Assert.That(SEntMan.GetComponent<AnimatedEmotesComponent>(synthetic).Emote?.Id, Is.EqualTo(Scream),
                "The synthetic patient can't scream at all, so the test shows nothing.");
        });
    }

    /// <summary>Runs the step on the patient's torso: whether it screamed, and the pain the torso gained.</summary>
    private (bool Screamed, FixedPoint2 Pain) Operate(EntityUid patient, EntityCoordinates coords)
    {
        // AnimatedEmotesSystem records every EmoteEvent the patient raises.
        var emotes = SEntMan.EnsureComponent<AnimatedEmotesComponent>(patient);
        emotes.Emote = null;

        var torso = SEntMan.System<SharedBodySystem>().GetBodyChildren(patient)
            .Single(part => part.Component.PartType == BodyPartType.Torso).Id;
        Assert.That(SEntMan.HasComponent<PainComponent>(torso), "The torso can't feel pain.");

        var pain = SEntMan.System<PainSystem>();
        var before = pain.GetRawPain(torso);
        var step = SEntMan.SpawnAttachedTo(StepProto, coords);
        var ev = new SurgeryStepEvent(patient, patient, torso, new List<EntityUid>(), step);
        SEntMan.EventBus.RaiseLocalEvent(step, ref ev);

        return (emotes.Emote?.Id == Scream, pain.GetRawPain(torso) - before);
    }
}
