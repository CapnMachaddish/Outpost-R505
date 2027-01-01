#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._WG.RaceDiona;
using Content.Client.Lobby;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.RaceDiona;
using Content.Shared._WG.Genitals.Events;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>Ripe fruit is drawn on the body, one layer for each, under what covers the head and gone when it is.</summary>
[TestOf(typeof(WGHangingFruitVisualsSystem))]
public sealed class HangingFruitTest : InteractionTest
{
    [Test]
    public async Task DrawnUntilPickedAndUnderAHelmet()
    {
        var target = await SpawnTarget("MobDiona");
        var mob = ToServer(target);
        await Set(3);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Shown(), Is.EqualTo(3));
            Assert.That(SEntMan.GetComponent<WGFruitBearerComponent>(mob).MaxFruit, Is.LessThanOrEqualTo(WGHangingFruitVisualsSystem.MaxShown), "some would have no spot");
        });

        await Set(1);
        await Client.WaitAssertion(() => Assert.That(Shown(), Is.EqualTo(1), "a picked fruit is still drawn"));

        await Server.WaitAssertion(() =>
        {
            var helmet = SEntMan.SpawnAttachedTo("ClothingHeadHelmetEVA", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(mob, helmet, "head", force: true), Is.True);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() => Assert.That(Shown(), Is.Zero, "it grows through a helmet"));

        await Server.WaitAssertion(() => Assert.That(SEntMan.System<InventorySystem>().TryUnequip(mob, "head", force: true), Is.True));
        await RunTicks(10);
        await Client.WaitAssertion(() => Assert.That(Shown(), Is.EqualTo(1), "it didn't come back from under the helmet"));

        await Server.WaitPost(() => SEntMan.RemoveComponent<WGHangingFruitComponent>(mob));
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var uid = ToClient(target);
            Assert.That(CEntMan.System<SpriteSystem>().LayerMapTryGet((uid, CEntMan.GetComponent<SpriteComponent>(uid)), WGHangingFruitVisualsSystem.LayerOf(0), out _, false), Is.False);
        });
        return;

        async Task Set(int count)
        {
            await Server.WaitPost(() =>
            {
                var hanging = SEntMan.EnsureComponent<WGHangingFruitComponent>(mob);
                hanging.Fruit = "FoodApple";
                hanging.Count = count;
                SEntMan.Dirty(mob, hanging);
            });
            await RunTicks(10);
        }

        int Shown()
        {
            return CountShown(CEntMan, ToClient(target));
        }
    }

    /// <summary>A custom body has them too, and they come back to where they were with the species' own.</summary>
    [Test]
    public async Task DrawnOnACustomBody()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        EntityUid doll = default;
        var key = string.Empty;
        var before = Array.Empty<Vector2>();
        await Client.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Diona");
            doll = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>().LoadProfileEntity(profile, null, false);
            var hanging = CEntMan.EnsureComponent<WGHangingFruitComponent>(doll);
            // As for a body that has just come into view: it is drawn before the state of its fruit is there.
            Assert.DoesNotThrow(() => CEntMan.EventBus.RaiseLocalEvent(doll, new HumanoidMarkingsAppliedEvent()));
            Assert.That(CountShown(CEntMan, doll), Is.Zero);
            hanging.Fruit = "FoodPumpkin";
            hanging.Count = 3;
            bodies.Refresh(doll);
            Assert.That(CountShown(CEntMan, doll), Is.EqualTo(3));
            before = Places();

            key = bodies.RegisterLocal(bodies.Template("Diona", profile.Sex)!);
            Wear(key);
        });
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(bodies.IsWorn(doll), Is.True, "the doll wears no custom body");
            Assert.That(CountShown(CEntMan, doll), Is.EqualTo(3));
            Wear(null);
        });
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(CountShown(CEntMan, doll), Is.EqualTo(3));
            Assert.That(Places(), Is.EqualTo(before), "the spots drifted");
            CEntMan.DeleteEntity(doll);
            bodies.ForgetLocal(key);
        });
        return;

        void Wear(string? rig)
        {
            var humanoid = CEntMan.GetComponent<HumanoidAppearanceComponent>(doll);
            humanoid.BodyRig = rig;
            humanoid.BodyRigPresent = ulong.MaxValue;
            bodies.Refresh(doll);
        }

        Vector2[] Places()
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(doll);
            return Enumerable.Range(0, 3).Select(i =>
            {
                Assert.That(CEntMan.System<SpriteSystem>().LayerMapTryGet((doll, sprite), WGHangingFruitVisualsSystem.LayerOf(i), out var index, false), Is.True);
                return ((SpriteComponent.Layer) sprite[index]).Offset;
            }).ToArray();
        }
    }

    private static int CountShown(IEntityManager entMan, EntityUid uid)
    {
        var sprite = entMan.GetComponent<SpriteComponent>(uid);
        return Enumerable.Range(0, WGHangingFruitVisualsSystem.MaxShown)
            .Count(i => entMan.System<SpriteSystem>().LayerMapTryGet((uid, sprite), WGHangingFruitVisualsSystem.LayerOf(i), out var index, false) && sprite[index].Visible);
    }
}
