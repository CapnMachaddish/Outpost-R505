#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.Server.Decals;
using Content.Shared._WG.SprayPainting.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.SprayPainter.Components;
using Content.Shared.Timing;
using NUnit.Framework;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.SprayPainting;

/// <summary>
/// The spray painter stamps, replaces and removes floor decals, and recolours marked furniture and lights.
/// </summary>
[TestFixture]
[TestOf(typeof(Content.Server._WG.SprayPainting.SprayPaintingSystem))]
public sealed class SprayPaintingTest
{
    private static readonly ProtoId<Content.Shared.Decals.DecalPrototype> Caution = "CautionGreyscale";
    private static readonly Color Red = Color.FromHex("#FF1212");
    private static readonly Color Blue = Color.FromHex("#0335FC");

    [Test]
    public async Task DecalIsPaintedReplacedAndRemoved()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var interaction = entMan.System<SharedInteractionSystem>();
        var decals = entMan.System<DecalSystem>();

        EntityUid user = default;
        EntityUid painter = default;

        await server.WaitPost(() =>
        {
            user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            painter = entMan.SpawnAttachedTo("SprayPainter", map.GridCoords);
            entMan.RemoveComponent<UseDelayComponent>(painter);
            entMan.GetComponent<TransformComponent>(user).LocalRotation = Angle.FromDegrees(90);

            var expansion = entMan.GetComponent<SprayPainterExpansionComponent>(painter);
            expansion.PickedDecal = Caution;
            expansion.PaintColor = Red;

            interaction.InteractDoAfter(user, painter, null, new EntityCoordinates(map.Grid, 0.5f, 0.5f), true);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var found = decals.GetDecalsIntersecting(map.Grid, new Box2(-0.1f, -0.1f, 1.1f, 1.1f)).ToList();
            Assert.That(found, Has.Count.EqualTo(1));
            Assert.That(found[0].Decal.Id, Is.EqualTo(Caution.Id));
            Assert.That(found[0].Decal.Color, Is.EqualTo(Red));
            Assert.That(found[0].Decal.Cleanable, Is.True);
            Assert.That(found[0].Decal.Angle, Is.EqualTo(Angle.Zero), "decals keep their own sprite direction");
        });

        await server.WaitPost(() =>
        {
            var expansion = entMan.GetComponent<SprayPainterExpansionComponent>(painter);
            expansion.PaintColor = Blue;
            interaction.InteractDoAfter(user, painter, null, new EntityCoordinates(map.Grid, 0.5f, 0.5f), true);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var found = decals.GetDecalsIntersecting(map.Grid, new Box2(-0.1f, -0.1f, 1.1f, 1.1f)).ToList();
            Assert.That(found, Has.Count.EqualTo(1), "repainting must replace the same pattern, not stack it");
            Assert.That(found[0].Decal.Color, Is.EqualTo(Blue));
        });

        await server.WaitPost(() =>
        {
            var expansion = entMan.GetComponent<SprayPainterExpansionComponent>(painter);
            expansion.AllowDuplicateDecals = true;
            expansion.PaintColor = Red;
            interaction.InteractDoAfter(user, painter, null, new EntityCoordinates(map.Grid, 0.5f, 0.5f), true);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var found = decals.GetDecalsIntersecting(map.Grid, new Box2(-0.1f, -0.1f, 1.1f, 1.1f)).ToList();
            Assert.That(found, Has.Count.EqualTo(2), "duplicate decals can be stacked when allowed");
            Assert.That(found.All(d => d.Decal.Id == Caution.Id), Is.True);
        });

        await server.WaitPost(() =>
        {
            var expansion = entMan.GetComponent<SprayPainterExpansionComponent>(painter);
            expansion.RemovePaint = true;
            interaction.InteractDoAfter(user, painter, null, new EntityCoordinates(map.Grid, 0.5f, 0.5f), true);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(decals.GetDecalsIntersecting(map.Grid, new Box2(-0.1f, -0.1f, 1.1f, 1.1f)), Is.Empty);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FullTileKeepsExistingDecal()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var interaction = entMan.System<SharedInteractionSystem>();
        var decals = entMan.System<DecalSystem>();

        EntityUid user = default;
        EntityUid painter = default;

        await server.WaitPost(() =>
        {
            user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            painter = entMan.SpawnAttachedTo("SprayPainter", map.GridCoords);
            entMan.RemoveComponent<UseDelayComponent>(painter);

            var expansion = entMan.GetComponent<SprayPainterExpansionComponent>(painter);
            expansion.PickedDecal = Caution;
            expansion.PaintColor = Red;

            interaction.InteractDoAfter(user, painter, null, new EntityCoordinates(map.Grid, 0.5f, 0.5f), true);
        });

        await pair.RunTicksSync(2);

        await server.WaitPost(() =>
        {
            var at = new EntityCoordinates(map.Grid, 0, 0);
            for (var i = 0; i < 8; i++)
                Assert.That(decals.TryAddDecal("Dirt", at, out _), Is.True);

            var expansion = entMan.GetComponent<SprayPainterExpansionComponent>(painter);
            expansion.PaintColor = Blue;
            interaction.InteractDoAfter(user, painter, null, new EntityCoordinates(map.Grid, 0.5f, 0.5f), true);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var found = decals.GetDecalsIntersecting(map.Grid, new Box2(-0.1f, -0.1f, 1.1f, 1.1f)).ToList();
            Assert.That(found.Count(d => d.Decal.Id == "Dirt"), Is.EqualTo(8));
            var caution = found.Single(d => d.Decal.Id == Caution.Id);
            Assert.That(caution.Decal.Color, Is.EqualTo(Red), "a rejected repaint must not delete the old decal");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FurnitureAndLightTakePaint()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var hands = entMan.System<SharedHandsSystem>();

        EntityUid user = default;
        EntityUid painter = default;
        EntityUid chair = default;
        EntityUid light = default;
        var originalLightColor = Color.White;

        await server.WaitPost(() =>
        {
            user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            painter = entMan.SpawnAttachedTo("SprayPainter", map.GridCoords);
            chair = entMan.SpawnAttachedTo("Chair", map.GridCoords);
            light = entMan.SpawnAttachedTo("AlwaysPoweredWallLight", map.GridCoords);

            var sprayPainter = entMan.GetComponent<SprayPainterComponent>(painter);
            sprayPainter.PipeSprayTime = TimeSpan.FromSeconds(0.05);

            var expansion = entMan.GetComponent<SprayPainterExpansionComponent>(painter);
            expansion.PaintColor = Red;

            originalLightColor = entMan.GetComponent<PointLightComponent>(light).Color;
            Assert.That(hands.TryPickupAnyHand(user, painter, checkActionBlocker: false));
        });

        await pair.RunTicksSync(1);

        await server.WaitPost(() =>
        {
            entMan.EventBus.RaiseLocalEvent(chair,
                new InteractUsingEvent(user, painter, chair, entMan.GetComponent<TransformComponent>(chair).Coordinates));
        });

        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<SprayPaintableComponent>(chair, out var paintable), Is.True);
            Assert.That(paintable!.PaintedColor, Is.EqualTo(Red));
        });

        await server.WaitPost(() =>
        {
            entMan.EventBus.RaiseLocalEvent(light,
                new InteractUsingEvent(user, painter, light, entMan.GetComponent<TransformComponent>(light).Coordinates));
        });

        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<SprayPaintableComponent>(light, out var paintable), Is.True);
            Assert.That(paintable!.PaintedColor, Is.EqualTo(Red));
            Assert.That(paintable.PaintSprite, Is.False);
            Assert.That(entMan.TryGetComponent<PointLightComponent>(light, out var pointLight), Is.True);
            Assert.That(pointLight!.Color, Is.EqualTo(Red));
        });

        await pair.RunTicksSync(5);

        await pair.Client.WaitAssertion(() =>
        {
            var client = pair.Client.EntMan;
            var clientChair = pair.ToClientUid(chair);
            var clientLight = pair.ToClientUid(light);

            Assert.That(client.GetComponent<Robust.Client.GameObjects.SpriteComponent>(clientChair).Color, Is.EqualTo(Red));
            Assert.That(client.GetComponent<Robust.Client.GameObjects.PointLightComponent>(clientLight).Color, Is.EqualTo(Red));
        });

        await server.WaitPost(() =>
        {
            entMan.GetComponent<SprayPainterExpansionComponent>(painter).RemovePaint = true;
            entMan.EventBus.RaiseLocalEvent(chair,
                new InteractUsingEvent(user, painter, chair, entMan.GetComponent<TransformComponent>(chair).Coordinates));
        });

        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var paintable = entMan.GetComponent<SprayPaintableComponent>(chair);
            Assert.That(paintable.PaintedColor, Is.Null);
            Assert.That(paintable.OriginalLightColor, Is.Null);
        });

        await server.WaitPost(() =>
        {
            entMan.EventBus.RaiseLocalEvent(light,
                new InteractUsingEvent(user, painter, light, entMan.GetComponent<TransformComponent>(light).Coordinates));
        });

        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var paintable = entMan.GetComponent<SprayPaintableComponent>(light);
            Assert.That(paintable.PaintedColor, Is.Null);
            Assert.That(paintable.OriginalLightColor, Is.Null);
            Assert.That(paintable.OriginalBulbColor, Is.Null);
            Assert.That(entMan.GetComponent<PointLightComponent>(light).Color, Is.EqualTo(originalLightColor));
        });

        await pair.RunTicksSync(5);

        await pair.Client.WaitAssertion(() =>
        {
            var client = pair.Client.EntMan;
            var clientChair = pair.ToClientUid(chair);
            var clientLight = pair.ToClientUid(light);

            Assert.That(client.GetComponent<Robust.Client.GameObjects.SpriteComponent>(clientChair).Color, Is.EqualTo(Color.White));
            Assert.That(client.GetComponent<Robust.Client.GameObjects.PointLightComponent>(clientLight).Color, Is.EqualTo(originalLightColor));
        });

        await pair.CleanReturnAsync();
    }
}
