using Content.Shared._Goobstation.Factory;
using Content.Shared._Goobstation.Factory.Filters;
using Content.Shared.Containers.ItemSlots;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>A robotic arm looks through a large pile a part at a time, and still gets to the one item its filter takes.</summary>
[TestFixture]
[TestOf(typeof(RoboticArmSystem))]
public sealed class WGRoboticArmPileTest
{
    private const string Wanted = "wanted crowbar";

    [Test]
    public async Task FindsTheOneItemItTakes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var arms = server.System<RoboticArmSystem>();
            var arm = entMan.SpawnAttachedTo("RoboticArm", map.GridCoords);
            var filter = entMan.SpawnAttachedTo("AutomationFilterName", map.GridCoords);
            var comp = entMan.GetComponent<RoboticArmComponent>(arm);
#pragma warning disable RA0002
            entMan.GetComponent<NameFilterComponent>(filter).Name = Wanted;
            Assert.That(server.System<ItemSlotsSystem>().TryInsert(arm, entMan.GetComponent<FilterSlotComponent>(arm).FilterSlot, filter, null), Is.True);

            // Looked at from the end, so the one it takes comes last.
            comp.InputItems.Clear();
            EntityUid wanted = default;
            for (var i = 0; i < 100; i++)
            {
                var item = entMan.SpawnAttachedTo("Crowbar", map.GridCoords);
                if (i == 0)
                {
                    wanted = item;
                    server.System<MetaDataSystem>().SetEntityName(item, Wanted);
                }

                comp.InputItems.Add((entMan.GetNetEntity(item), false));
            }
#pragma warning restore RA0002

            var looks = 0;
            while (looks < 10 && !arms.TryPickupAny((arm, comp)))
                looks++;

            Assert.That(comp.HeldItem, Is.EqualTo(wanted), "The arm never got to the item it takes.");
            Assert.That(looks, Is.EqualTo(3), "The arm looked through the whole pile at once.");
        });

        await pair.CleanReturnAsync();
    }
}
