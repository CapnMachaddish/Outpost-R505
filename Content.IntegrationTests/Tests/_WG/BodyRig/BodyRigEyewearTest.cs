#nullable enable
using System.Numerics;
using Content.Client.Lobby;
using Content.Shared._WG.BodyRig;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>Eyewear with art of its own for a species is moved once on a custom body, by the body's eyes anchor.</summary>
[TestOf(typeof(ClientBodyRigSystem))]
public sealed class BodyRigEyewearTest
{
    private const string Species = "Resomi";
    private const int Down = 5;

    [Test]
    [TestCase("ClothingEyesHudMedical", "eyes", true, "equipped-EYES")]
    [TestCase("ClothingEyesHudDiagnostic", "eyes", true, "equipped-EYES")]
    [TestCase("ClothingEyesGlassesSunglasses", "eyes", true, "equipped-EYES")]
    [TestCase("ClothingEyesHudMedical", "eyes", false, "equipped-EYES-resomi")]
    [TestCase("ClothingHeadHatChickenhead", "head", true, "equipped-HELMET-resomi")]
    public async Task ArtFollowsAnchor(string prototype, string slot, bool anchored, string expected)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entMan = client.EntMan;
        var bodies = client.System<ClientBodyRigSystem>();
        var sprites = client.System<SpriteSystem>();
        var lobby = client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(Species);

        EntityUid doll = default;
        EntityUid item = default;
        string key = default!;
        await client.WaitPost(() =>
        {
            doll = lobby.LoadProfileEntity(profile, null, false);
            item = entMan.Spawn(prototype, MapCoordinates.Nullspace);
            Assert.That(client.System<InventorySystem>().TryEquip(doll, item, slot, silent: true, force: true), Is.True);

            var rig = bodies.Template(Species, profile.Sex)!;
            if (anchored)
            {
                var anchor = new BodyRigAnchor { Slot = BodyRigRules.AnchorFor(slot)!.Value };
                Array.Fill(anchor.Y, Down);
                rig.Anchors.Add(anchor);
            }

            key = bodies.RegisterLocal(rig);
            var humanoid = entMan.GetComponent<HumanoidAppearanceComponent>(doll);
            humanoid.BodyRig = key;
            humanoid.BodyRigPresent = ulong.MaxValue;
            bodies.Refresh(doll);
        });
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            Assert.That(bodies.IsWorn(doll), Is.True, "The doll wears the body.");
            var sprite = new Entity<SpriteComponent?>(doll, entMan.GetComponent<SpriteComponent>(doll));
            Assert.That(sprites.LayerMapTryGet(sprite, $"{slot}-0", out var index, false), Is.True, "The item is drawn.");
            var layer = (SpriteComponent.Layer) sprite.Comp![index];
            var move = anchored ? new Vector2(0, -Down) / EyeManager.PixelsPerMeter : Vector2.Zero;
            Assert.Multiple(() =>
            {
                Assert.That(layer.State.Name, Is.EqualTo(expected));
                Assert.That(layer.Offset, Is.EqualTo(move));
            });
        });

        await client.WaitPost(() =>
        {
            entMan.DeleteEntity(item);
            entMan.DeleteEntity(doll);
            bodies.ForgetLocal(key);
        });
        await pair.CleanReturnAsync();
    }
}
