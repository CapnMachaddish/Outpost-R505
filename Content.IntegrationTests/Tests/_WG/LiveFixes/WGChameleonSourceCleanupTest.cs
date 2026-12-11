#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.LiveFixes;
using Content.Shared.Polymorph.Components;
using NUnit.Framework;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>
/// A chameleon disguise forgets the object it copied as that object is deleted. It kept pointing at it, so every state
/// sent for the disguise afterwards failed to resolve it.
/// </summary>
[TestFixture]
[TestOf(typeof(WGChameleonSourceCleanupSystem))]
public sealed class WGChameleonSourceCleanupTest : InteractionTest
{
    private const string Source = "Welder";

    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task DeletedSourceIsForgottenTest()
    {
        await SpawnTarget(Source);
        await InteractUsing("ChameleonProjector");
        await RunTicks(5);

        EntityUid disguise = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent(SPlayer, out ChameleonDisguisedComponent? disguised),
                "The projector did not disguise its user.");
            disguise = disguised!.Disguise;
            var source = STarget!.Value;
            var comp = SEntMan.GetComponent<ChameleonDisguiseComponent>(disguise);
            Assert.That(comp.SourceEntity, Is.EqualTo(source));

            SEntMan.DeleteEntity(SEntMan.SpawnEntity(Source, MapCoordinates.Nullspace));
            Assert.That(comp.SourceEntity, Is.EqualTo(source), "Deleting another object made the disguise forget its own.");

            // Sends the state a player who walks up to the disguise later would get. An error logged for it fails the test.
            SEntMan.DeleteEntity(source);
            SEntMan.Dirty(disguise, comp);
        });
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<ChameleonDisguiseComponent>(disguise);
            Assert.Multiple(() =>
            {
                Assert.That(comp.SourceEntity, Is.EqualTo(EntityUid.Invalid), "The disguise still points at its deleted source.");
                Assert.That(comp.SourceProto?.Id, Is.EqualTo(Source));
            });
        });

        await Client.WaitAssertion(() =>
        {
            var fresh = CEntMan.SpawnEntity(Source, MapCoordinates.Nullspace);
            var expected = Layers(fresh);
            Assert.Multiple(() =>
            {
                Assert.That(expected.Any(layer => layer.Visible), "The prototype itself draws nothing, so it proves nothing.");
                Assert.That(Layers(CEntMan.GetEntity(SEntMan.GetNetEntity(disguise))), Is.EqualTo(expected),
                    "The disguise is not drawn as its source's prototype.");
            });
            CEntMan.DeleteEntity(fresh);
        });
    }

    private List<(string? Rsi, string? State, bool Visible)> Layers(EntityUid uid)
    {
        return CEntMan.GetComponent<SpriteComponent>(uid).AllLayers
            .Cast<SpriteComponent.Layer>()
            .Select(layer => (layer.ActualRsi?.Path.ToString(), layer.State.Name, layer.Visible))
            .ToList();
    }
}
