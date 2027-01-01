#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Bonfires;
using Content.Server._WG.RaceMoth;
using Content.Server.Light.Components;
using Content.Server.Light.EntitySystems;
using Content.Shared._WG.RaceMoth;
using Content.Shared.Flash;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Light.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.StatusEffect;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.RaceMoth;

/// <summary>
/// A moth feels lamps, flares and fires that are set down, near ones by their tile and far ones by direction only. It
/// never feels one that is carried or dark, waits a minute between looks, and pays for a flash twice over.
/// </summary>
[TestFixture]
[TestOf(typeof(WGLampBearingsSystem))]
public sealed class LampBearingsTest
{
    private const string Moth = "WGTestBearingsMoth";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestBearingsMoth
  parent: MobMoth
  components:
  - type: WGLampBearings
    delay: 0.5
";

    [Test]
    public async Task FeelsOnlyLightsThatAreSetDown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (moth, floor) = await SetUp(pair);
        var bearings = entMan.System<WGLampBearingsSystem>();
        var lanterns = entMan.System<HandheldLightSystem>();
        EntityUid lantern = default, dark = default, carried = default, flare = default, fire = default, carrier = default;

        await server.WaitPost(() =>
        {
            lantern = entMan.SpawnAttachedTo("Lantern", floor.Offset(new Vector2(5f, 0f)));
            dark = entMan.SpawnAttachedTo("Lantern", floor.Offset(new Vector2(6f, 0f)));
            carried = entMan.SpawnAttachedTo("Lantern", floor.Offset(new Vector2(7f, 0f)));
            carrier = entMan.SpawnAttachedTo("MobHuman", floor.Offset(new Vector2(6f, 0f)));
            fire = entMan.SpawnAttachedTo("Bonfire", floor.Offset(new Vector2(3f, 1f)));
            flare = entMan.SpawnAttachedTo("Flare", floor.Offset(new Vector2(20f, 1f)));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            bool Light(EntityUid uid) => lanterns.TurnOn(uid, (uid, entMan.GetComponent<HandheldLightComponent>(uid)));

            Assert.That(Light(lantern) && Light(carried), Is.True, "Precondition: the lanterns won't light.");
            Assert.That(entMan.System<ExpendableLightSystem>().TryActivate((flare, entMan.GetComponent<ExpendableLightComponent>(flare))), Is.True);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(carrier, carried), Is.True, "Precondition: nobody carries a light.");

            var here = new Vector2i(0, 2);
            var (near, far) = bearings.Feel(moth);
            Assert.Multiple(() =>
            {
                Assert.That(near, Is.EqualTo(new[] { here + new Vector2i(3, 1), here + new Vector2i(5, 0) }), "wrong lights near by, or out of order");
                Assert.That(far, Is.EqualTo(new[] { WGLampGlowsEvent.DirectionTo(new Vector2(20f, 1f)) }), "a far flare should give a direction and nothing else");
            });

            // One that is dragged along goes where someone goes.
            Assert.That(entMan.System<PullingSystem>().TryStartPull(carrier, lantern), Is.True, "Precondition: nobody can drag the lantern.");
            Assert.That(bearings.Feel(moth).Near, Is.EqualTo(new[] { here + new Vector2i(3, 1) }), "a dragged lantern gave its bearer away");
            entMan.System<PullingSystem>().TryStopPull(lantern, entMan.GetComponent<PullableComponent>(lantern));

            // Whoever puts the light out is gone from it.
            entMan.System<WGBonfireFuelSystem>().SetLit((fire, entMan.GetComponent<WGBonfireFuelComponent>(fire)), false);
            lanterns.TurnOff((lantern, entMan.GetComponent<HandheldLightComponent>(lantern)));
            entMan.DeleteEntity(flare);
            var (nothing, nowhere) = bearings.Feel(moth);
            Assert.That(nothing, Is.Empty);
            Assert.That(nowhere, Is.Empty);
            Assert.That(entMan.Deleted(dark), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task KeepsStillThenWaitsAndPaysForAFlash()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (moth, floor) = await SetUp(pair);
        var bearings = entMan.System<WGLampBearingsSystem>();

        double Flash()
        {
            entMan.System<SharedFlashSystem>().Flash(moth, null, null, TimeSpan.FromSeconds(4), 0.8f, displayPopup: false);
            Assert.That(entMan.System<StatusEffectsSystem>().TryGetTime(moth, "Flashed", out var time), "The flash didn't land.");
            return (time!.Value.Item2 - server.ResolveDependency<IGameTiming>().CurTime).TotalSeconds;
        }

        // Broken off by a step, it starts no wait and shows nothing.
        await server.WaitAssertion(() =>
        {
            // Without gravity the moth would drift, which isn't a step and breaks nothing off.
            var gravity = entMan.EnsureComponent<GravityComponent>(entMan.GetComponent<TransformComponent>(moth).MapUid!.Value);
            gravity.Enabled = true;
            gravity.Inherent = true;
            entMan.System<SharedGravitySystem>().RefreshWeightless(moth.Owner);
            Assert.That(entMan.System<SharedGravitySystem>().IsWeightless(moth.Owner), Is.False, "Precondition: the moth floats.");

            entMan.SpawnAttachedTo("Bonfire", floor.Offset(new Vector2(3f, 0f)));
            Assert.That(bearings.TrySettle(moth), Is.True);
            entMan.System<SharedTransformSystem>().SetCoordinates(moth, floor.Offset(new Vector2(1f, 1f)));
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(moth.Comp.LookingUntil, Is.EqualTo(TimeSpan.Zero), "a moth that moved still felt the fire");
            Assert.That(bearings.TrySettle(moth), Is.True, "a look that was broken off used the wait up");
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(moth.Comp.LookingUntil, Is.GreaterThan(TimeSpan.Zero), "it kept still and felt nothing");
            Assert.That(bearings.TrySettle(moth), Is.False, "it felt for light twice in a minute");
            Assert.That(Flash(), Is.EqualTo(8d).Within(0.1d), "A flash should blind twice as long.");
            Assert.That(Flash(), Is.EqualTo(8d).Within(0.1d), "Two flashes at once added up.");
        });

        // A second flash while the first still blinds is a flash of its own.
        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
            Assert.That(Flash(), Is.EqualTo(8d).Within(0.1d), "A flash inside another didn't blind twice as long."));

        await pair.CleanReturnAsync();
    }

    /// <summary>A moth on the third row of a long deck, and where it stands.</summary>
    private static async Task<(Entity<WGLampBearingsComponent> Moth, EntityCoordinates Floor)> SetUp(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var floor = new EntityCoordinates(map.Grid, new Vector2(0.5f, 2.5f));
        EntityUid moth = default;
        await server.WaitPost(() =>
        {
            MothTestKit.LayDeck(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, 24);
            moth = entMan.SpawnAttachedTo(Moth, floor);
            MothTestKit.Protect(entMan, moth);
        });
        await pair.RunTicksSync(5);
        return ((moth, entMan.GetComponent<WGLampBearingsComponent>(moth)), floor);
    }
}
