#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The Moyo art is wired to states that exist. Nothing else checks that: the server never opens a texture, so a wrong
/// state name only shows as a blank limb on a client.
/// </summary>
[TestFixture]
public sealed class MoyoArtTest
{
    private const string Species = "WGMoyo";

    /// <summary>
    /// Every base sprite of the species loads with four directions, including the Male and Female variants the Head and
    /// Chest layers look up by name, and every Moyo marking does too, in a category the species gives points to.
    /// </summary>
    [Test]
    public async Task SpeciesAndMarkingSpritesLoadTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var prototypes = client.ResolveDependency<IPrototypeManager>();
        var resources = client.ResolveDependency<IResourceCache>();

        await client.WaitAssertion(() =>
        {
            var species = prototypes.Index<SpeciesPrototype>(Species);
            var sprites = prototypes.Index<HumanoidSpeciesBaseSpritesPrototype>(species.SpriteSet);
            // The budgets a character gets, as the creator builds them: MarkingSet adds one slot per undergarment
            // category to every species, whatever its points prototype lists.
            var points = new MarkingSet(species.MarkingPoints, client.ResolveDependency<MarkingManager>(), prototypes).Points;

            Assert.Multiple(() =>
            {
                foreach (var (layer, id) in sprites.Sprites)
                {
                    var variants = new List<string> { id };
                    if (HumanoidVisualLayersExtension.HasSexMorph(layer))
                        variants.AddRange(new[] { $"{id}{Sex.Male}", $"{id}{Sex.Female}" });

                    foreach (var variant in variants)
                    {
                        Assert.That(prototypes.TryIndex<HumanoidSpeciesSpriteLayer>(variant, out var baseLayer),
                            $"{layer}: no humanoidBaseSprite {variant}.");
                        if (baseLayer?.BaseSprite is SpriteSpecifier.Rsi rsi)
                            AssertState(resources, rsi, $"{layer} ({variant})");
                    }
                }

                var markings = 0;
                foreach (var marking in prototypes.EnumeratePrototypes<MarkingPrototype>())
                {
                    if (marking.SpeciesRestrictions is not { } restrictions || !restrictions.Contains(Species))
                        continue;

                    markings++;
                    Assert.That(points.TryGetValue(marking.MarkingCategory, out var category) && category.Points > 0,
                        $"{marking.ID}: the species gives no {marking.MarkingCategory} points, so nobody can pick it.");
                    foreach (var sprite in marking.Sprites)
                    {
                        Assert.That(sprite, Is.TypeOf<SpriteSpecifier.Rsi>(), $"{marking.ID}: a marking sprite is an RSI state.");
                        if (sprite is SpriteSpecifier.Rsi rsi)
                            AssertState(resources, rsi, marking.ID);
                    }
                }

                Assert.That(markings, Is.GreaterThanOrEqualTo(37), "the antennae, the tail and the 35 body markings.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A Moyo part on the floor or in the analyzer draws from the Moyo RSI, head and torso with the _f states.</summary>
    [Test]
    public async Task PartSpritesLoadTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var prototypes = client.ResolveDependency<IPrototypeManager>();
        var entities = client.EntMan;

        await client.WaitAssertion(() =>
        {
            var parts = prototypes.EnumeratePrototypes<EntityPrototype>()
                .Where(proto => !proto.Abstract && proto.ID.StartsWith("WGPartMoyo"))
                .Select(proto => proto.ID)
                .ToList();
            Assert.That(parts, Has.Count.EqualTo(11), "ten Moyo parts and the hollow head the biofabricator grows.");

            Assert.Multiple(() =>
            {
                foreach (var id in parts)
                {
                    var part = entities.SpawnEntity(id, MapCoordinates.Nullspace);
                    var sprite = entities.GetComponent<SpriteComponent>(part);
                    Assert.That(sprite.BaseRSI?.Path.ToString(), Does.EndWith("_WG/Moyo/Mobs/Species/moyo_parts.rsi"),
                        $"{id}: a Moyo part wears the Moyo art.");
                    foreach (var layer in sprite.AllLayers)
                    {
                        Assert.That(layer.ActualRsi?.TryGetState(layer.RsiState, out _) == true,
                            $"{id}: no state {layer.RsiState} in {layer.ActualRsi?.Path}.");
                    }

                    entities.DeleteEntity(part);
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Every Moyo organ wears the Moyo organ art: each sprite layer's state exists, and so do the four-direction in-hand
    /// states under the held prefix the organ inherits from its human parent (brain, eyeballs, heart, lungs, stomach).
    /// </summary>
    [Test]
    public async Task OrganSpritesLoadTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var prototypes = client.ResolveDependency<IPrototypeManager>();
        var entities = client.EntMan;

        await client.WaitAssertion(() =>
        {
            var organs = prototypes.EnumeratePrototypes<EntityPrototype>()
                .Where(proto => !proto.Abstract && proto.ID.StartsWith("WGOrganMoyo"))
                .Select(proto => proto.ID)
                .ToList();
            Assert.That(organs, Has.Count.EqualTo(6), "five Moyo organs and the grown macrochondria.");

            Assert.Multiple(() =>
            {
                foreach (var id in organs)
                {
                    var organ = entities.SpawnEntity(id, MapCoordinates.Nullspace);
                    var sprite = entities.GetComponent<SpriteComponent>(organ);
                    var rsi = sprite.BaseRSI;
                    Assert.That(rsi?.Path.ToString(), Does.EndWith("_WG/Moyo/Mobs/Species/moyo_organs.rsi"),
                        $"{id}: a Moyo organ wears the Moyo organ art.");
                    Assert.That(sprite.AllLayers.Any(), $"{id}: no sprite layers.");
                    foreach (var layer in sprite.AllLayers)
                    {
                        Assert.That(layer.ActualRsi?.TryGetState(layer.RsiState, out _) == true,
                            $"{id}: no state {layer.RsiState} in {layer.ActualRsi?.Path}.");
                    }

                    var prefix = entities.GetComponent<ItemComponent>(organ).HeldPrefix;
                    Assert.That(prefix, Is.Not.Null, $"{id}: no held prefix, so no in-hand sprite.");
                    foreach (var hand in new[] { "left", "right" })
                    {
                        Assert.That(rsi?.TryGetState($"{prefix}-inhand-{hand}", out var state) == true && state.RsiDirections == RsiDirectionType.Dir4,
                            $"{id}: no four-direction state {prefix}-inhand-{hand} in {rsi?.Path}.");
                    }

                    entities.DeleteEntity(organ);
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    private static void AssertState(IResourceCache resources, SpriteSpecifier.Rsi sprite, string what)
    {
        var path = SpriteSpecifierSerializer.TextureRoot / sprite.RsiPath;
        Assert.That(resources.TryGetResource<RSIResource>(path, out var resource), $"{what}: no RSI at {path}.");
        if (resource == null)
            return;

        Assert.That(resource.RSI.TryGetState(sprite.RsiState, out var state), $"{what}: no state {sprite.RsiState} in {path}.");
        if (state != null)
            Assert.That(state.RsiDirections, Is.EqualTo(RsiDirectionType.Dir4), $"{what}: {sprite.RsiState} has four directions.");
    }
}
