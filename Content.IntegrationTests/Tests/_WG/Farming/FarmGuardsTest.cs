using System.Collections.Generic;
using Content.Server._WG.Farming;
using Content.Shared.Interaction;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Farming;

/// <summary>A farm animal can be petted from the round's first minute, and a machine that goes with its map drops nothing.</summary>
[TestFixture]
public sealed class FarmGuardsTest
{
    [Test]
    public async Task AnAnimalNeverPettedCanBePetted()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var farmer = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var hen = entMan.SpawnEntity("MobChicken", map.GridCoords);
            var mood = entMan.EnsureComponent<WGAnimalMoodComponent>(hen);
            var before = mood.Mood;

            // The first pet counts, however young the round is; a second straight after doesn't.
            entMan.EventBus.RaiseLocalEvent(hen, new InteractHandEvent(farmer, hen));
            Assert.That(mood.Mood, Is.GreaterThan(before), "A hen never petted before couldn't be petted.");
            var petted = mood.Mood;
            entMan.EventBus.RaiseLocalEvent(hen, new InteractHandEvent(farmer, hen));
            Assert.That(mood.Mood, Is.EqualTo(petted), "A second pet straight away counted.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AMachineGoingWithItsMapDropsNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var containers = entMan.System<SharedContainerSystem>();
        var maps = entMan.System<SharedMapSystem>();

        // Eggs lying loose anywhere: what a machine's queue drops.
        List<EntityUid> LooseEggs()
        {
            var found = new List<EntityUid>();
            var query = entMan.AllEntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var uid, out var meta))
            {
                if (meta.EntityPrototype?.ID == "FoodEgg" && !entMan.IsQueuedForDeletion(uid) && !entMan.Deleted(uid)
                    && !containers.IsEntityInContainer(uid))
                    found.Add(uid);
            }

            return found;
        }

        EntityUid Queued(MapCoordinates at)
        {
            var farmer = entMan.SpawnEntity("MobHuman", at);
            var mayo = entMan.SpawnEntity("WGFarmMayoMachine", at);
            for (var i = 0; i < 3; i++)
                entMan.EventBus.RaiseLocalEvent(mayo, new InteractUsingEvent(farmer, entMan.SpawnEntity("FoodEgg", at), mayo, entMan.GetComponent<TransformComponent>(mayo).Coordinates));
            Assert.That(entMan.GetComponent<WGProcessorComponent>(mayo).Queue, Has.Count.EqualTo(2));
            return mayo;
        }

        await server.WaitAssertion(() =>
        {
            // Taken apart or destroyed where it stands, a machine still hands its queue back.
            maps.CreateMap(out var first);
            var broken = Queued(new MapCoordinates(0, 0, first));
            var before = LooseEggs().Count;
            entMan.DeleteEntity(broken);
            Assert.That(LooseEggs().Count - before, Is.EqualTo(2), "A destroyed machine kept its queue.");
            foreach (var egg in LooseEggs())
                entMan.DeleteEntity(egg);
            maps.DeleteMap(first);

            // Going with its whole map, as with a sold ship or the round's end, it drops nothing and logs nothing.
            maps.CreateMap(out var second);
            Queued(new MapCoordinates(0, 0, second));
            maps.DeleteMap(second);
            Assert.That(LooseEggs(), Is.Empty, "A machine deleted with its map left its queue behind.");
        });

        await pair.CleanReturnAsync();
    }
}
