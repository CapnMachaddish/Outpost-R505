#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Server.Projectiles;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Projectiles;
using Content.Shared.Research.Prototypes;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>Handheld guns have no armor-piercing rounds, and one saved before they were removed loads as the ordinary round.</summary>
[TestFixture]
public sealed class ArmorPiercingRoundsTest
{
    /// <summary>Armor penetration from which a round counts as armor-piercing. The strongest ordinary one, .50 BMG, has 0.4.</summary>
    private const float Piercing = 0.5f;

    /// <summary>The only rounds their guns take, so there is no ordinary one beside them.</summary>
    private static readonly string[] OnlyRounds =
    [
        "Cartridge8x65mmSKR", "Cartridge8x65mmSKRIncendiary", "Cartridge145x114mm", "CartridgeShenzhen",
    ];

    [Test]
    public async Task NoRoundOrRecipeIsArmorPiercing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ProtoMan;
        var factory = server.EntMan.ComponentFactory;

        await server.WaitAssertion(() =>
        {
            var rounds = new HashSet<string>();
            foreach (var proto in protoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || pair.IsTestPrototype(proto) || OnlyRounds.Contains(proto.ID) ||
                    !proto.TryComp<ItemComponent>(out _, factory))
                    continue;

                // A cartridge fires another prototype; a crossbow bolt is its own projectile.
                var fired = proto;
                if (proto.TryComp<CartridgeAmmoComponent>(out var cartridge, factory) &&
                    !protoMan.TryIndex(cartridge.Prototype, out fired))
                    continue;

                if (IsPiercing(fired!, factory))
                    rounds.Add(proto.ID);
            }

            var recipes = protoMan.EnumeratePrototypes<LatheRecipePrototype>()
                .Where(recipe => recipe.Result is { } result && protoMan.TryIndex(result, out var made) &&
                                 (rounds.Contains(made.ID) || Holds(made, rounds, factory)))
                .Select(recipe => recipe.ID)
                .ToList();

            Assert.Multiple(() =>
            {
                Assert.That(rounds, Is.Empty, "These handheld rounds pierce armor.");
                Assert.That(recipes, Is.Empty, "These recipes make rounds that pierce armor.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Saves the ordinary item, writes the removed id over its own as an old save has it, and loads that.</summary>
    [TestCase("Magazine556x45mmFMJ", "Magazine556x45mmPlasteelAP")]
    [TestCase("Magazine68x52mmCaseless", "Magazine68x52mmCaselessPlasteelAP")]
    [TestCase("SpeedLoader357_magnumFMJ", "SpeedLoader357_magnumAP")]
    [TestCase("AmmoBox12_gaugeSlug", "AmmoBox12_gaugeSlugAP")]
    [TestCase("AmmoBox23x75mmBuckshot", "AmmoBox23x75mmFlechette")]
    public async Task SavedMagazineLoadsAsTheOrdinaryOne(string ordinary, string removed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var loader = entMan.System<MapLoaderSystem>();

        await server.WaitAssertion(() =>
        {
            Assert.That(server.ProtoMan.HasIndex<EntityPrototype>(removed), Is.False, $"{removed} exists again.");

            var fresh = entMan.SpawnAttachedTo(ordinary, map.GridCoords);
            using var writer = new StringWriter();
            Assert.That(loader.TrySaveEntity(fresh, writer), Is.True);
            var data = writer.ToString().Replace(ordinary, removed);
            Assert.That(data, Does.Contain(removed), "Precondition: the save names the removed id.");

            using var reader = new StringReader(data);
            Assert.That(loader.TryLoadEntity(reader, nameof(SavedMagazineLoadsAsTheOrdinaryOne), out var loaded), Is.True);
            var uid = loaded!.Value.Owner;

            var expected = entMan.GetComponent<BallisticAmmoProviderComponent>(fresh);
            var ammo = entMan.GetComponent<BallisticAmmoProviderComponent>(uid);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID, Is.EqualTo(ordinary));
                Assert.That(ammo.Proto, Is.EqualTo(expected.Proto));
                Assert.That(ammo.Count, Is.EqualTo(expected.Count).And.GreaterThan(0));
            });

            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With no armor-piercing rounds left, the light calibers still scratch a Juggernaut, for well under any 7.62.</summary>
    [Test]
    public async Task LightRoundsHurtAJuggernautLessThanHeavyOnes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var inventory = entMan.System<InventorySystem>();
        var projectiles = entMan.System<ProjectileSystem>();

        await server.WaitAssertion(() =>
        {
            // A fresh wearer for each round, so no hit adds to another's wounds.
            float Hit(string round, float gunModifier = 1f)
            {
                var wearer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                var suit = entMan.SpawnAttachedTo("ClothingOuterHardsuitJuggernaut", map.GridCoords);
                Assert.That(inventory.TryEquip(wearer, suit, "outerClothing", silent: true, force: true), Is.True);

                var shot = entMan.SpawnAttachedTo(round, map.GridCoords);
                var projectile = entMan.GetComponent<ProjectileComponent>(shot);
                projectile.Damage *= gunModifier;
                var dealt = projectiles.ProjectileCollide(
                    (shot, projectile, entMan.GetComponent<PhysicsComponent>(shot)), wearer);
                entMan.DeleteEntity(wearer);
                return dealt?.GetTotal().Float() ?? 0f;
            }

            var heavy = new[] { "Bullet762x39mmFMJ", "Bullet762x51mmFMJ", "Bullet762x54mmRFMJ" }.Min(round => Hit(round));
            Assert.Multiple(() =>
            {
                foreach (var round in new[] { "Bullet9x19mmFMJ", "Bullet45_ACPFMJ", "Bullet556x45mmFMJ", "Bullet68x52mmCaseless" })
                    Assert.That(Hit(round), Is.GreaterThan(0f).And.LessThan(heavy * 0.6f), round);

                // Three times the damage is too heavy to bounce, so it isn't halved: six times the grazing hit.
                Assert.That(Hit("Bullet556x45mmFMJ", 3f), Is.EqualTo(6f * Hit("Bullet556x45mmFMJ")).Within(0.2f),
                    "A gun that adds damage lost some of it to the plate.");
            });
        });

        await pair.CleanReturnAsync();
    }

    private static bool IsPiercing(EntityPrototype fired, IComponentFactory factory)
    {
        return fired.TryComp<ProjectileComponent>(out var projectile, factory) &&
               (projectile.IgnoreResistances || projectile.ArmorPenetration >= Piercing) ||
               fired.TryComp<HitscanBasicDamageComponent>(out var hitscan, factory) &&
               (hitscan.IgnoreResistances || hitscan.ArmorPenetration >= Piercing);
    }

    private static bool Holds(EntityPrototype proto, HashSet<string> rounds, IComponentFactory factory)
    {
        return proto.TryComp<BallisticAmmoProviderComponent>(out var ballistic, factory) &&
               ballistic.Proto is { } round && rounds.Contains(round) ||
               proto.TryComp<RevolverAmmoProviderComponent>(out var revolver, factory) &&
               revolver.FillPrototype is { } fill && rounds.Contains(fill);
    }
}
