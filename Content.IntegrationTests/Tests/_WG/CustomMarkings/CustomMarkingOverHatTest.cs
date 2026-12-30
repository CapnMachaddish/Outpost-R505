#nullable enable
using System.Collections.Generic;
using Content.Client._WG.CustomMarkings;
using Content.Client.Humanoid;
using Content.Client.Inventory;
using Content.Shared._WG.CustomMarkings;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests._WG.CustomMarkings;

/// <summary>
/// Art on top of clothing draws over the hat, on preview dolls as on bodies. Dolls, harpies and IPCs draw the helmet
/// cover's layer below the hat, and the art used to go under that layer.
/// </summary>
[TestFixture]
[TestOf(typeof(CustomMarkingSystem))]
public sealed class CustomMarkingOverHatTest
{
    private const string Hat = "ClothingHeadHatGreysoft";
    private static readonly string Hash = new('6', CustomMarkingRules.HashLength);

    [TestCase("Human")]
    [TestCase("Harpy")]
    [TestCase("IPC")]
    public async Task DrawnOverTheHatTest(string species)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species)
            .WithCustomMarkings(new List<CustomMarking> { new(Hash, CustomMarkingPlacement.Front) });

        await client.WaitAssertion(() =>
        {
            var entMan = client.EntMan;

            // Covers every facing, so some of it lies on any body.
            var art = new CustomMarkingArt();
            for (var facing = 0; facing < CustomMarkingRules.Facings; facing++)
            {
                for (var y = 0; y < CustomMarkingRules.FrameSize; y++)
                {
                    for (var x = 0; x < CustomMarkingRules.FrameSize; x++)
                    {
                        art.SetPixel(0, facing, x, y, new Rgba32(255, 0, 0, 255));
                    }
                }
            }

            CustomMarkingResources.For(client.ResolveDependency<IResourceCache>()).Store(Hash, art.ToPng());

            var doll = entMan.Spawn(
                client.ResolveDependency<IPrototypeManager>().Index<SpeciesPrototype>(species).DollPrototype,
                MapCoordinates.Nullspace);
            var humanoids = entMan.System<HumanoidAppearanceSystem>();
            humanoids.LoadProfile(doll, profile);

            // The hat put on after the art was added, then the art rebuilt under a hat already worn.
            var hat = entMan.Spawn(Hat, MapCoordinates.Nullspace);
            Assert.That(entMan.System<InventorySystem>().TryEquip(doll, hat, "head", true, true), Is.True, "the doll puts the hat on");
            AssertOverHat(entMan, doll, "the doll");
            humanoids.LoadProfile(doll, profile);
            AssertOverHat(entMan, doll, "the doll, drawn again");
            entMan.DeleteEntity(doll);
        });

        // A body in the game.
        EntityUid body = default;
        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var prototype = server.ProtoMan.Index<SpeciesPrototype>(species).Prototype;
            body = entMan.SpawnAtPosition(prototype, map.GridCoords);
            entMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(body, profile);
            var hat = entMan.SpawnAtPosition(Hat, map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(body, hat, "head", true, true), Is.True, "the body puts the hat on");
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
        });

        // Until the client has the body, asking the pair for it there throws.
        var net = server.EntMan.GetNetEntity(body);
        var shown = false;
        for (var tick = 0; tick < 300 && !shown; tick++)
        {
            await pair.RunTicksSync(1);
            await client.WaitPost(() => shown = client.EntMan.TryGetEntity(net, out var seen) && IsDressed(client.EntMan, seen.Value));
        }

        await client.WaitAssertion(() => AssertOverHat(client.EntMan, pair.ToClientUid(body), "the body"));
        await pair.CleanReturnAsync();
    }

    /// <summary>Whether the client has drawn both the marking and the hat on a body.</summary>
    private static bool IsDressed(IEntityManager entMan, EntityUid uid)
    {
        return entMan.TryGetComponent(uid, out SpriteComponent? sprite)
            && entMan.System<SpriteSystem>().LayerMapTryGet((uid, sprite), CustomMarkingSystem.LayerKey(0), out _, false)
            && entMan.TryGetComponent(uid, out InventorySlotsComponent? slots)
            && slots.VisualLayerKeys.TryGetValue("head", out var keys)
            && keys.Count > 0;
    }

    private static void AssertOverHat(IEntityManager entMan, EntityUid uid, string who)
    {
        var sprites = entMan.System<SpriteSystem>();
        var sprite = new Entity<SpriteComponent?>(uid, entMan.GetComponent<SpriteComponent>(uid));
        Assert.That(sprites.LayerMapTryGet(sprite, CustomMarkingSystem.LayerKey(0), out var marking, false), Is.True,
            $"{who} shows the marking");
        Assert.That(entMan.GetComponent<InventorySlotsComponent>(uid).VisualLayerKeys.TryGetValue("head", out var keys)
            && keys.Count > 0, Is.True, $"{who} shows the hat");

        foreach (var key in keys!)
        {
            Assert.That(sprites.LayerMapTryGet(sprite, key, out var hat, false), Is.True, $"{who} has the hat's layer {key}");
            Assert.That(marking, Is.GreaterThan(hat), $"{who} draws the marking over the hat");
        }
    }
}
