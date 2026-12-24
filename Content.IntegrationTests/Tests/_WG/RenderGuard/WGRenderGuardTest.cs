#nullable enable
using System.Linq;
using System.Reflection;
using Content.Client._WG.RenderGuard;
using Content.Client.Interactable.Components;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Salvage.Fulton;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._WG.RenderGuard;

/// <summary>
/// Sprites that throw while they are drawn black out the screen for good. The headless client draws nothing, so these
/// check that no such sprite is made, or that it is repaired.
/// </summary>
[TestFixture]
[TestOf(typeof(WGRenderGuardSystem))]
public sealed class WGRenderGuardTest : InteractionTest
{
    private const string Source = "Crowbar";

    /// <summary>What a fulton lifts is drawn flying off as itself, whatever shader passes it has.</summary>
    [Test]
    public async Task FultonedThingFliesOffTest()
    {
        await SpawnTarget(Source);
        await Client.WaitAssertion(() =>
        {
            var target = CTarget!.Value;
            var sprites = CEntMan.System<SpriteSystem>();
            CEntMan.GetComponent<InteractionOutlineComponent>(target).OnMouseEnter(target, true, 1);
            Assert.That(sprites.GetPostShaders(target), Is.Not.Empty, "The target was never outlined.");

            // The message is only for the fulton systems.
            var type = typeof(SharedFultonSystem).GetNestedType("FultonAnimationMessage", BindingFlags.NonPublic)!;
            var message = Activator.CreateInstance(type)!;
            type.GetField("Entity")!.SetValue(message, CEntMan.GetNetEntity(target));
            type.GetField("Coordinates")!.SetValue(message,
                CEntMan.GetNetCoordinates(CEntMan.GetComponent<TransformComponent>(target).Coordinates));
            CEntMan.EventBus.RaiseEvent(EventSource.Network, message);

            var flying = EntityUid.Invalid;
            var query = CEntMan.AllEntityQueryEnumerator<TimedDespawnComponent, SpriteComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out _, out _, out var meta))
            {
                if (meta.EntityPrototype == null && CEntMan.IsClientSide(uid))
                    flying = uid;
            }

            Assert.That(flying, Is.Not.EqualTo(EntityUid.Invalid), "Nothing flies off.");
            var layers = CEntMan.GetComponent<SpriteComponent>(target).AllLayers.Count();
            Assert.Multiple(() =>
            {
                Assert.That(sprites.GetPostShaders(flying), Is.Empty, "The flying copy kept a shader pass.");
                Assert.That(CEntMan.GetComponent<SpriteComponent>(flying).AllLayers.Count(), Is.EqualTo(layers + 1),
                    "The flying copy isn't the target and a balloon.");
            });
            CEntMan.DeleteEntity(flying);
        });
    }

    /// <summary>A pass without a shader and a mask without its layer are taken out of the drawing; the rest stays.</summary>
    [Test]
    public async Task BrokenSpriteIsRepairedTest()
    {
        await SpawnTarget(Source);
        await Client.WaitAssertion(() =>
        {
            var target = CTarget!.Value;
            var guard = CEntMan.System<WGRenderGuardSystem>();
            var sprites = CEntMan.System<SpriteSystem>();
            guard.Repair(); // Whatever else is there isn't this test's.
            CEntMan.GetComponent<InteractionOutlineComponent>(target).OnMouseEnter(target, true, 1);

            var broken = CEntMan.Spawn(null, MapCoordinates.Nullspace);
            var sprite = CEntMan.AddComponent<SpriteComponent>(broken);
            Client.ResolveDependency<ISerializationManager>()
                .CopyTo(CEntMan.GetComponent<SpriteComponent>(target), ref sprite, notNullableOverride: true);
            Assert.That(sprites.GetPostShaders(broken).Single().Shader, Is.Null, "The serializer copies shaders now.");

            var body = sprites.AddBlankLayer((broken, sprite));
            var mask = sprites.AddBlankLayer((broken, sprite));
            mask.CopyToShaderParameters = new SpriteComponent.CopyToShaderParameters("gone");

            var repaired = guard.Repair();
            Assert.Multiple(() =>
            {
                Assert.That(repaired, Has.Count.EqualTo(2));
                Assert.That(sprites.GetPostShaders(broken), Is.Empty, "The pass without a shader is still there.");
                Assert.That(mask.Visible, Is.False, "The mask without its layer is still drawn.");
                Assert.That(body.Visible, Is.True, "An intact layer was hidden.");
                Assert.That(sprites.GetPostShaders(target), Is.Not.Empty, "An intact pass was removed.");
                Assert.That(guard.Repair(), Is.Empty, "The sprite is still broken.");
            });
            CEntMan.DeleteEntity(broken);
        });
    }
}
