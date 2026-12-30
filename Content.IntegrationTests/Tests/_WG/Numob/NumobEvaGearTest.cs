#nullable enable
using System.Collections.Generic;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>A mob fetches pressure gear only if bad air can hurt it, so soldiers leave the suits in crates alone.</summary>
[TestFixture]
[TestOf(typeof(MobEvaGearSystem))]
public sealed class NumobEvaGearTest
{
    private const string Guardsman = "MobPDVBaseA";
    private const string Suit = "ClothingOuterHardsuitJuggernaut";

    /// <summary>In vacuum beside a crate with a suit in it, a guardsman takes nothing and a human takes the suit.</summary>
    [Test]
    public async Task OnlyABodyVacuumHurtsTakesTheSuit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var suit = StoredSuit(em, map);
            var guard = NumobTestKit.Mob(em, Guardsman, map.GridCoords);
            var human = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            em.EnsureComponent<MobEvaGearComponent>(human);

            var gear = em.System<MobEvaGearSystem>();
            Assert.That(em.HasComponent<MobEvaGearComponent>(guard), "Precondition: the guardsman's family has the Eva trait.");
            Assert.Multiple(() =>
            {
                Assert.That(gear.ShouldDress(guard), Is.False, "a guardsman vacuum can't hurt wants a suit");
                Assert.That(gear.WantsGearForAir(guard), Is.False, "a guardsman vacuum can't hurt goes for a suit");
                Assert.That(gear.TryFind(guard, out _), Is.False, "a guardsman vacuum can't hurt picked a piece to fetch");
                Assert.That(gear.ShouldDress(human), "a human in vacuum doesn't want a suit");
                Assert.That(gear.TryFind(human, out var found), "a human in vacuum found no suit");
                Assert.That(found, Is.EqualTo(suit), "a human in vacuum goes for something other than the suit");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With its hostile off the grid, a guardsman in good air leaves the suit in the crate too.</summary>
    [Test]
    public async Task GuardsmanTakesNoSuitForAHostileOffTheGrid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        await server.WaitPost(() => NumobTestKit.Floor(pair, map, 5, 5, gravity: true));
        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            NumobTestKit.FillAir(pair, map);
            StoredSuit(em, map);
            var guard = NumobTestKit.Mob(em, Guardsman, NumobTestKit.Tile(map, 2, 2));
            var hostile = em.SpawnAtPosition("MobHuman", NumobTestKit.Tile(map, 12, 2));
            NumobTestKit.Freeze(em, server.Timing, guard, hostile);

            var gear = em.System<MobEvaGearSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(em.GetComponent<TransformComponent>(hostile).GridUid, Is.Null, "Precondition: the hostile is off the grid.");
                Assert.That(gear.WantsGearAway(guard), Is.False, "a guardsman goes for a suit to chase a hostile in space");
                Assert.That(gear.TryFind(guard, out _), Is.False, "a guardsman picked a piece to chase a hostile in space");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>No mob whose suit can't be stripped off its body ever wants one, or the suit is lost for the round.</summary>
    [Test]
    public async Task NoMobWantsASuitThatCannotBeStripped()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var gear = em.System<MobEvaGearSystem>();
            var takers = new List<string>();
            var seen = 0;
            foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract
                    || pair.IsTestPrototype(proto)
                    || !proto.TryComp<InventoryComponent>(out var inventory, em.ComponentFactory)
                    || !proto.HasComp<HTNComponent>(em.ComponentFactory)
                    || !KeepsItsSuit(server.ProtoMan, inventory))
                    continue;

                var mob = em.SpawnAttachedTo(proto.ID, map.GridCoords);
                em.EnsureComponent<NumobComponent>(mob);
                if (em.HasComponent<MobEvaGearComponent>(mob))
                {
                    seen++;
                    if (gear.ShouldDress(mob))
                        takers.Add(proto.ID);
                }

                em.DeleteEntity(mob);
            }

            Assert.That(seen, Is.GreaterThan(0), "Precondition: some mobs with a suit slot that can't be stripped have the Eva trait.");
            Assert.That(takers, Is.Empty, "mobs that would take a suit nobody can take back");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Whether the body's suit slot takes an hour or more to strip.</summary>
    private static bool KeepsItsSuit(IPrototypeManager prototypes, InventoryComponent inventory)
    {
        foreach (var slot in prototypes.Index<InventoryTemplatePrototype>(inventory.TemplateId).Slots)
        {
            if (slot.SlotFlags.HasFlag(SlotFlags.OUTERCLOTHING) && slot.StripTime >= TimeSpan.FromHours(1))
                return true;
        }

        return false;
    }

    /// <summary>A hardsuit in a closed, unlocked crate on the test grid.</summary>
    private static EntityUid StoredSuit(IEntityManager em, TestMapData map)
    {
        var crate = em.SpawnAttachedTo("CrateGenericSteel", map.GridCoords);
        var suit = em.SpawnAttachedTo(Suit, map.GridCoords);
        Assert.That(em.System<EntityStorageSystem>().Insert(suit, crate), "Precondition: the suit goes in the crate.");
        return suit;
    }
}
