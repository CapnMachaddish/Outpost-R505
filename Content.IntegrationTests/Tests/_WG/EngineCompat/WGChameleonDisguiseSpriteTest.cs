#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.Interactable.Components;
using Content.Client.Polymorph.Systems;
using Content.Client.Verbs;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Polymorph.Components;
using NUnit.Framework;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.EngineCompat;

/// <summary>
/// A chameleon projector's disguise is drawn as the object it copies, and a right-click finds it. Since engine v288 a
/// sprite's layers are built as the component is added, so a sprite that was added and then filled in had none: the
/// disguise drew nothing, its user was invisible and nobody, admins included, could right-click them (2026-12-09).
/// </summary>
/// <remarks>
/// Every test ends with its map deleted while the user is still disguised, which used to delete the disguise twice.
/// </remarks>
[TestFixture]
[TestOf(typeof(ChameleonProjectorSystem))]
public sealed class WGChameleonDisguiseSpriteTest : InteractionTest
{
    private const string Projector = "ChameleonProjector";

    protected override string PlayerPrototype => "MobHuman";

    /// <summary>An item drawn from one state, an item with a hidden layer and a structure.</summary>
    [TestCase("Crowbar")]
    [TestCase("Welder")]
    [TestCase("CrateGeneric")]
    public async Task DisguiseIsDrawnAsItsSourceTest(string source)
    {
        await SpawnTarget(source);

        // The cursor is over the source as it is clicked, so its sprite carries the hover outline.
        await Client.WaitPost(() =>
            CEntMan.GetComponent<InteractionOutlineComponent>(CTarget!.Value).OnMouseEnter(CTarget.Value, true, 1));
        await InteractUsing(Projector);
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var disguise = Disguise();
            var sprites = CEntMan.System<SpriteSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(sprites.GetPostShaders(CTarget!.Value), Is.Not.Empty, "The source was never outlined.");
                AssertDrawnAs(disguise, CTarget.Value);
                AssertRightClickFinds(disguise);
                Assert.That(sprites.GetPostShaders(disguise), Is.Empty, "The disguise kept its source's hover outline.");
                Assert.That(CEntMan.GetComponent<SpriteComponent>(CPlayer).Visible, Is.False,
                    "The user is still drawn under the disguise.");
            });
        });
    }

    /// <summary>A client with no sprite to copy, as for a source that never came into its view, draws the prototype's.</summary>
    [Test]
    public async Task DisguiseIsDrawnFromThePrototypeTest()
    {
        const string source = "Welder";
        await SpawnTarget(source);
        await Client.WaitPost(() => CEntMan.RemoveComponent<SpriteComponent>(CTarget!.Value));
        await InteractUsing(Projector);
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var disguise = Disguise();
            var fresh = CEntMan.SpawnEntity(source, MapCoordinates.Nullspace);
            Assert.Multiple(() =>
            {
                AssertDrawnAs(disguise, fresh);
                AssertRightClickFinds(disguise);
            });
            CEntMan.DeleteEntity(fresh);
        });
    }

    /// <summary>The client's disguise entity for the player.</summary>
    private EntityUid Disguise()
    {
        Assert.That(CEntMan.TryGetComponent(CPlayer, out ChameleonDisguisedComponent? disguised),
            "The projector did not disguise its user.");
        Assert.That(CEntMan.EntityExists(disguised!.Disguise), "The client has no disguise entity.");
        return disguised.Disguise;
    }

    private void AssertDrawnAs(EntityUid disguise, EntityUid source)
    {
        var expected = Layers(source);
        Assert.That(expected.Any(layer => layer.Visible), "The source itself draws nothing, so it proves nothing.");
        Assert.That(Layers(disguise), Is.EqualTo(expected), "The disguise is not drawn as its source.");
        Assert.That(CEntMan.GetComponent<SpriteComponent>(disguise).Visible, "The disguise's sprite is hidden.");
    }

    /// <summary>
    /// The context menu starts from the sprites under the cursor, so a sprite with no layers is never listed. A headless
    /// client has no view to hold the cursor's position against, so the eye's field of view is off for the lookup.
    /// </summary>
    private void AssertRightClickFinds(EntityUid disguise)
    {
        var eye = Client.ResolveDependency<IEyeManager>().CurrentEye;
        var fov = eye.DrawFov;
        eye.DrawFov = false;
        var position = CEntMan.System<SharedTransformSystem>().GetMapCoordinates(disguise);
        var found = CEntMan.System<VerbSystem>().TryGetEntityMenuEntities(position, out var entities);
        eye.DrawFov = fov;

        Assert.That(found && entities!.Contains(disguise), "A right-click on the disguise does not list it.");
    }

    private List<(string? Rsi, string? State, bool Visible)> Layers(EntityUid uid)
    {
        return CEntMan.GetComponent<SpriteComponent>(uid).AllLayers
            .Cast<SpriteComponent.Layer>()
            .Select(layer => (layer.ActualRsi?.Path.ToString(), layer.State.Name, layer.Visible))
            .ToList();
    }
}
