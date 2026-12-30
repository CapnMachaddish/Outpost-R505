#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Interaction;
using Content.Shared.Rotatable;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.DecorImport;

/// <summary>A stool drawn from one side only stays upright when the player on it turns (report 2939).</summary>
[TestFixture]
public sealed class StoolRotationTest
{
    private const string StoolSprites = "/Textures/_WG/DecorImport/Structures/Furniture/stools";

    [Test]
    public async Task BarStoolStaysUprightUnderTurningPlayer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid stool = default;

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var xforms = em.System<SharedTransformSystem>();
            stool = em.SpawnAttachedTo("PolarisBedChairModernBarStool", map.GridCoords);
            var player = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player, player);
            Assert.That(em.System<SharedBuckleSystem>().TryBuckle(player, player, stool), Is.True);

            var target = xforms.GetWorldPosition(stool) + new Vector2(0, 3);
            Assert.That(em.System<RotateToFaceSystem>().TryFaceCoordinates(player, target), Is.True);
            Assert.That(xforms.GetWorldRotation(stool).EqualsApprox(Angle.FromWorldVec(new Vector2(0, 1)), 0.01), Is.True,
                "The stool turns with the player.");
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var uid = client.EntMan.GetEntity(server.EntMan.GetNetEntity(stool));
            Assert.That(client.EntMan.GetComponent<SpriteComponent>(uid).NoRotation, Is.True, "Its picture stays upright.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OneDirectionStoolsStayUpright()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var factory = client.EntMan.ComponentFactory;
            var turning = new List<string>();
            var upright = 0;

            foreach (var proto in client.ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract
                    || !proto.HasComp<StrapComponent>(factory)
                    || !proto.TryComp<RotatableComponent>(out var rotatable, factory)
                    || !rotatable.RotateWhileAnchored)
                    continue;

                var uid = client.EntMan.Spawn(proto.ID);
                var sprite = client.EntMan.GetComponent<SpriteComponent>(uid);
                if (sprite.BaseRSI is { } rsi
                    && rsi.Path.ToString().StartsWith(StoolSprites)
                    && sprite.AllLayers.Any(l => rsi.TryGetState(l.RsiState, out var state) && state.RsiDirections == RsiDirectionType.Dir1))
                {
                    if (sprite.NoRotation)
                        upright++;
                    else
                        turning.Add(proto.ID);
                }

                client.EntMan.DeleteEntity(uid);
            }

            Assert.That(turning, Is.Empty, "These stools have one picture, which turns with the player.");
            Assert.That(upright, Is.GreaterThan(0));
        });

        await pair.CleanReturnAsync();
    }
}
