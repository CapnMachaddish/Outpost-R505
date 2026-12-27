#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server.Administration.Systems;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>A limb that a heal puts in a lost prosthetic's place is drawn as the species' own (report 2770).</summary>
[TestFixture]
[TestOf(typeof(SharedHumanoidAppearanceSystem))]
public sealed class AugmentRegrownLimbTest
{
    private const string Prosthetic = "SpeedLeftLeg";
    private const string ProstheticLook = "MobCyberneticBishopLLeg";

    [Test]
    public async Task RegrownLegIsNotDrawnAsTheProsthetic()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var bodies = server.System<SharedBodySystem>();
        var detach = server.System<WolfmedBodySystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var humanoid = entities.GetComponent<HumanoidAppearanceComponent>(mob);

            (EntityUid Id, BodyPartComponent Component) Leg() =>
                bodies.GetBodyChildrenOfType(mob, BodyPartType.Leg, symmetry: BodyPartSymmetry.Left).First();
            string? Look() => humanoid.CustomBaseLayers.GetValueOrDefault(HumanoidVisualLayers.LLeg).Id?.Id;

            var own = Leg();
            var slot = own.Component.ParentSlot!.Value.Id;
            var torso = bodies.GetParentPartOrNull(own.Id)!.Value;
            Assert.That(detach.TryDetachPart(own.Id), Is.True);

            var prosthetic = entities.SpawnAttachedTo(Prosthetic, map.GridCoords);
            Assert.That(bodies.AttachPart(torso, slot, prosthetic), Is.True);
            Assert.That(Look(), Is.EqualTo(ProstheticLook), "Precondition: the prosthetic is drawn.");

            Assert.That(detach.TryDetachPart(prosthetic), Is.True);
            entities.System<RejuvenateSystem>().PerformRejuvenate(mob);

            Assert.That(Leg().Id, Is.Not.EqualTo(prosthetic), "The heal gave no new leg.");
            Assert.That(Look(), Is.Not.EqualTo(ProstheticLook), "The new leg is drawn as the prosthetic.");

            entities.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }
}
