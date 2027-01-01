#nullable enable
using System.Linq;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Storage;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>A shell box hands its next round to a free hand, and fills a bandolier it is used on.</summary>
[TestFixture]
public sealed class AmmoBoxHandlingTest
{
    private const string Box = "AmmoBox12_gaugeBuckshot";
    private const string Shell = "ShellShotgun12_gaugeBuckshot";

    [Test]
    public async Task BoxFeedsHandAndBandolier()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var hands = server.System<SharedHandsSystem>();
            var interaction = server.System<SharedInteractionSystem>();
            var user = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var box = entities.SpawnAttachedTo(Box, map.GridCoords);
            var bandolier = entities.SpawnAttachedTo("ClothingBeltBandolier", map.GridCoords);
            var ammo = entities.GetComponent<BallisticAmmoProviderComponent>(box);
            var full = ammo.Count;
            Assert.That(hands.TryForcePickupAnyHand(user, box, false));

            interaction.UseInHandInteraction(user, box, false, false);
            Assert.That(ammo.Count, Is.EqualTo(full - 1));
            Assert.That(hands.EnumerateHeld(user).Any(held =>
                    entities.GetComponent<MetaDataComponent>(held).EntityPrototype?.ID == Shell),
                "The shell didn't go to the free hand.");

            // Both hands are full now, so the next one drops as before.
            interaction.UseInHandInteraction(user, box, false, false);
            Assert.That(ammo.Count, Is.EqualTo(full - 2));
            Assert.That(hands.EnumerateHeld(user).Count(), Is.EqualTo(2));

            interaction.InteractUsing(user, box, bandolier, map.GridCoords, false, false);
            Assert.That(entities.GetComponent<StorageComponent>(bandolier).Container.ContainedEntities,
                Has.Count.EqualTo(full - 2));
            Assert.That(ammo.Count, Is.Zero);
        });
        await pair.CleanReturnAsync();
    }
}
