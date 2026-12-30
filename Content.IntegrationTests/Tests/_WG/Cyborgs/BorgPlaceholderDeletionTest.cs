#nullable enable
using System.Linq;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Interaction.Systems;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>A cyborg's gripper item and its placeholder, as the client sees them go.</summary>
[TestFixture]
public sealed class BorgPlaceholderDeletionTest
{
    /// <summary>
    /// A card taken out of a gripper module forgets its placeholder as soon as the module is deleted. The server logged an
    /// error when it next sent the card's state.
    /// </summary>
    [Test]
    public async Task DeletedModuleIsForgottenAtOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var module = entMan.SpawnAttachedTo("WGBorgModuleGripper", map.GridCoords);
            var stowed = containers.GetContainer(module, "nf-droppable-items");
            var card = stowed.ContainedEntities.Single(entMan.HasComponent<WGBorgIdCardComponent>);
            Assert.That(containers.Remove(card, stowed), Is.True);
            var removeable = entMan.GetComponent<HandPlaceholderRemoveableComponent>(card);
            Assert.That(entMan.EntityExists(removeable.Placeholder), Is.True, "Precondition: the card has a placeholder.");

            entMan.DeleteEntity(module);
            Assert.That(removeable.Placeholder, Is.EqualTo(EntityUid.Invalid));
            entMan.DeleteEntity(card);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Deleting whoever holds a gripper item leaves its placeholder in the module. The client used to put it in the hand
    /// of the entity being deleted, which threw and skipped the rest of that state's deletions.
    /// </summary>
    [Test]
    public async Task DeletedHolderLeavesPlaceholderInModule()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid holder = default, module = default, placeholder = default;

        await server.WaitPost(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var placeholders = entMan.System<HandPlaceholderSystem>();
            holder = entMan.SpawnAttachedTo(null, map.GridCoords);
            module = entMan.SpawnAttachedTo(null, map.GridCoords);
            var hand = containers.EnsureContainer<Container>(holder, "hand");
            var spare = containers.EnsureContainer<Container>(module, "placeholders");
            var item = entMan.SpawnAttachedTo("Crowbar", map.GridCoords);
            Assert.That(containers.Insert(item, hand), Is.True);
            Assert.That(containers.Insert(entMan.SpawnAttachedTo("Wrench", map.GridCoords), hand), Is.True);
            placeholders.SpawnPlaceholder(spare, item, "Crowbar", new EntityWhitelist());
            placeholders.SetEnabled(item, true);
            placeholder = spare.ContainedEntities[0];
        });
        await pair.RunTicksSync(5);

        var netHolder = entMan.GetNetEntity(holder);
        await client.WaitAssertion(() => Assert.That(client.EntMan.TryGetEntity(netHolder, out _), Is.True, "the client never got the holder."));

        await server.WaitPost(() => entMan.DeleteEntity(holder));
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            Assert.That(client.EntMan.TryGetEntity(netHolder, out _), Is.False, "the client kept the deleted holder.");
            var seen = client.EntMan.GetEntity(entMan.GetNetEntity(placeholder));
            Assert.That(client.EntMan.GetComponent<TransformComponent>(seen).ParentUid,
                Is.EqualTo(client.EntMan.GetEntity(entMan.GetNetEntity(module))), "the client took the placeholder out of its module.");
        });
        await pair.CleanReturnAsync();
    }
}
