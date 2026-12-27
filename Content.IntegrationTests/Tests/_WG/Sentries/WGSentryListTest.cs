#nullable enable
using System.Numerics;
using Content.Server._WG.Sentries;
using Content.Shared.Access.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Sentries;

/// <summary>A sentry spares whoever carries a listed ID or job, stops when they put it away, and takes orders only from those who set it down.</summary>
[TestFixture]
[TestOf(typeof(WGSentryListSystem))]
public sealed class WGSentryListTest
{
    [Test]
    public async Task SentrySparesListedCardsAndJobs()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var lists = em.System<WGSentryListSystem>();
            var factions = em.System<NpcFactionSystem>();
            var hands = em.System<SharedHandsSystem>();
            var grid = map.Grid.Owner;

            var owner = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
            var sentry = em.SpawnAttachedTo("WeaponTurretAsmgtHostileUniversallyDeployed", new EntityCoordinates(grid, new Vector2(1.5f, 0.5f)));
            var visitor = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(8.5f, 0.5f)));
            var card = em.SpawnAttachedTo("PassengerIDCard", new EntityCoordinates(grid, new Vector2(8.5f, 0.5f)));
            var list = (sentry, em.GetComponent<WGSentryListComponent>(sentry));

            Assert.That(lists.MayEdit(sentry, owner), Is.True, "Whoever stood by it can edit the list.");
            Assert.That(lists.MayEdit(sentry, visitor), Is.False);
            Assert.That(hands.TryPickupAnyHand(visitor, card, checkActionBlocker: false), Is.True);
            Assert.That(factions.IsIgnored(sentry, visitor), Is.False);

            Assert.That(lists.ToggleCard(list, card), Is.True);
            Assert.That(factions.IsIgnored(sentry, visitor), Is.True, "A listed card is spared.");
            Assert.That(lists.ToggleCard(list, card), Is.False);
            Assert.That(factions.IsIgnored(sentry, visitor), Is.False, "A dropped card is a target again.");

            var job = em.GetComponent<IdCardComponent>(card).JobIcon;
            Assert.That(lists.ToggleJob(list, job), Is.True);
            Assert.That(factions.IsIgnored(sentry, visitor), Is.True, "A listed job is spared.");
            lists.ToggleJob(list, job);
            Assert.That(factions.IsIgnored(sentry, visitor), Is.False);
            Assert.That(factions.IsIgnored(sentry, owner), Is.True, "The list never costs the owner their place.");
        });

        await pair.CleanReturnAsync();
    }
}
