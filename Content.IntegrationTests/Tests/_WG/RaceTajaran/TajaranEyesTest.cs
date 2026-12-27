#nullable enable
using System.Numerics;
using Content.Client._WG.RaceTajaran;
using Content.Server.Traits;
using Content.Shared._WG.RaceTajaran;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Flash;
using Content.Shared.Inventory;
using Content.Shared.NightVision;
using Content.Shared.Overlays;
using Content.Shared.StatusEffect;
using Content.Shared.Traits;
using Robust.Client.ComponentTrees;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.RaceTajaran;

/// <summary>Night vision shines back in someone else's light, and a flash blinds it for longer.</summary>
[TestFixture]
[TestOf(typeof(SharedWGEyeShineSystem))]
public sealed class TajaranEyesTest
{
    private static readonly ProtoId<TraitPrototype> Golden = "WGGoldenNightEyes";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTajaranEyesTestLamp
  components:
  - type: PointLight
    radius: 6
    energy: 2
";

    [Test]
    public async Task FlashBlindsOpenNightEyesForLonger()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var flash = entMan.System<SharedFlashSystem>();
        var status = entMan.System<StatusEffectsSystem>();
        var vision = entMan.System<SharedNightVisionSystem>();

        EntityUid on = default, off = default;
        await server.WaitPost(() =>
        {
            on = entMan.SpawnAttachedTo("MobTajaran", map.GridCoords);
            off = entMan.SpawnAttachedTo("MobTajaran", map.GridCoords);
            vision.SetEnabled(on, true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            double Flashed(EntityUid uid)
            {
                flash.Flash(uid, null, null, TimeSpan.FromSeconds(4), 0.8f, displayPopup: false);
                Assert.That(status.TryGetTime(uid, "Flashed", out var time), "The flash didn't land.");
                return (time!.Value.Item2 - time.Value.Item1).TotalSeconds;
            }

            Assert.Multiple(() =>
            {
                Assert.That(Flashed(on), Is.EqualTo(6d).Within(0.1d), "Night vision should cost half as long again.");
                Assert.That(Flashed(off), Is.EqualTo(4d).Within(0.1d), "A flash lasts longer with night vision off.");
                Assert.That(Flashed(on), Is.EqualTo(6d).Within(0.1d), "One flash was stretched twice.");
            });
        });

        // A second later five of the six are left, and a new flash is worth six again.
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            flash.Flash(on, null, null, TimeSpan.FromSeconds(4), 0.8f, displayPopup: false);
            Assert.That(status.TryGetTime(on, "Flashed", out var time), Is.True);
            Assert.That((time!.Value.Item2 - server.ResolveDependency<IGameTiming>().CurTime).TotalSeconds,
                Is.EqualTo(6d).Within(0.1d), "a second flash inside the first blinds for less");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What a gray pixel looks like through a night vision's phosphor.</summary>
    private static float Brightness(Color phosphor)
    {
        return phosphor.R * 0.2126f + phosphor.G * 0.7152f + phosphor.B * 0.0722f;
    }

    [Test]
    public async Task GoldenEyesRecolorAndNothingElse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var traits = entMan.System<TraitSystem>();

        await server.WaitAssertion(() =>
        {
            var trait = server.ProtoMan.Index(Golden);
            var cat = entMan.SpawnAttachedTo("MobTajaran", map.GridCoords);
            var human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(traits.WgTraitConditionsMet(cat, "Captain", trait), Is.True);
            Assert.That(traits.WgTraitConditionsMet(human, "Captain", trait), Is.False, "a human can pick a cat's eyes");

            var vision = entMan.GetComponent<NightVisionComponent>(cat);
            var (picture, lighting, amplification) = (vision.PhosphorColor, vision.LightingColor, vision.Amplification);
            var goggles = Brightness(Color.FromHex("#00FF00"));
            Assert.That(Brightness(picture), Is.EqualTo(goggles).Within(0.01f), "silver isn't as bright as the goggles' green");
            entMan.AddComponents(cat, trait.Components, false);
            Assert.Multiple(() =>
            {
                Assert.That(Brightness(vision.PhosphorColor), Is.EqualTo(goggles).Within(0.01f), "gold isn't as bright as the goggles' green");
                Assert.That(vision.PhosphorColor, Is.Not.EqualTo(picture));
                Assert.That(vision.LightingColor, Is.EqualTo(lighting));
                Assert.That(vision.Amplification, Is.EqualTo(amplification));
                Assert.That(entMan.GetComponent<WGEyeShineComponent>(cat).Color, Is.EqualTo(Color.FromHex("#FFD257")));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShinesInSomeoneElsesLight()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var vision = entMan.System<SharedNightVisionSystem>();
        var inventory = entMan.System<InventorySystem>();
        var transform = entMan.System<SharedTransformSystem>();
        var shine = client.System<WGEyeShineSystem>();

        var middle = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
        EntityUid cat = default, lamp = default, glasses = default, wall = default, mask = default;
        await server.WaitPost(() =>
        {
            TajaranTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, 10);
            cat = entMan.SpawnAttachedTo("MobTajaran", middle);
            TajaranTestKit.Protect(entMan, cat);
            transform.SetWorldRotation(cat, Angle.FromWorldVec(Vector2.UnitX));
            server.PlayerMan.SetAttachedEntity(pair.Player!, entMan.SpawnAttachedTo("MobHuman", middle.Offset(new Vector2(3f, 1f))));
        });

        bool Shines(Vector2 from)
        {
            var uid = pair.ToClientUid(cat);
            var here = client.System<SharedTransformSystem>().GetMapCoordinates(uid);
            client.System<LightTreeSystem>().UpdateTreePositions(); // a test client draws no frames, which is when this runs
            return shine.ShinesFor((uid, client.EntMan.GetComponent<WGEyeShineComponent>(uid)), here.Offset(from));
        }

        async Task Expect(bool front, string why)
        {
            await pair.RunTicksSync(10);
            await client.WaitAssertion(() => Assert.That(Shines(new Vector2(5f, 0f)), Is.EqualTo(front), why));
        }

        await Expect(false, "shines with night vision off");
        await server.WaitPost(() => vision.SetEnabled(cat, true));
        await Expect(false, "shines in the dark");

        await server.WaitPost(() => lamp = entMan.SpawnAttachedTo("WGTajaranEyesTestLamp", middle.Offset(new Vector2(1f, 0f))));
        await Expect(true, "doesn't shine in a lamp's light");
        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Shines(new Vector2(9f, 0f)), Is.False, "shines past its range");
                Assert.That(Shines(new Vector2(-5f, 0f)), Is.False, "shines out of the back of the head");
            });
        });

        // Out of sight behind a wall, where thermal vision would still draw the body.
        await server.WaitPost(() => wall = entMan.SpawnAttachedTo("WallSolid", middle.Offset(new Vector2(3f, 0f))));
        await Expect(false, "shines through a wall");
        await server.WaitPost(() => entMan.DeleteEntity(wall));

        // The cat's own light doesn't count.
        await server.WaitPost(() => transform.SetParent(lamp, cat));
        await Expect(false, "shines in its own light");
        await server.WaitPost(() => transform.SetCoordinates(lamp, middle.Offset(new Vector2(1f, 0f))));
        await Expect(true, "stopped shining");

        await server.WaitPost(() =>
        {
            mask = entMan.SpawnAttachedTo("ClothingMaskGas", middle);
            Assert.That(inventory.TryEquip(cat, mask, "mask", silent: true, force: true));
        });
        await Expect(false, "shines through a mask");
        await server.WaitPost(() => entMan.System<MaskSystem>().SetToggled(mask, true));
        await Expect(true, "a mask pulled down hides the eyes");

        await server.WaitPost(() =>
        {
            glasses = entMan.SpawnAttachedTo("ClothingEyesGlassesSunglasses", middle);
            Assert.That(inventory.TryEquip(cat, glasses, "eyes", silent: true, force: true));
        });
        await Expect(false, "shines through dark glasses");

        await pair.CleanReturnAsync();
    }
}