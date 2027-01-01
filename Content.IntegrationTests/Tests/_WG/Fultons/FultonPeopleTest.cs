#nullable enable
using System.Numerics;
using Content.Server.Salvage;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Salvage.Fulton;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Fultons;

/// <summary>Fultons lift the dead, the critical and the cuffed, and leave everyone else where they are.</summary>
[TestFixture]
[TestOf(typeof(FultonSystem))]
public sealed class FultonPeopleTest
{
    public enum Condition
    {
        Able,
        Dead,
        Cuffed,
        ComesTo,
    }

    [TestCase(Condition.Able, false)]
    [TestCase(Condition.Dead, true)]
    [TestCase(Condition.Cuffed, true)]
    [TestCase(Condition.ComesTo, false)]
    public async Task LiftsOnlyTheHelpless(Condition condition, bool lifted)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mobs = server.System<MobStateSystem>();
        var map = await pair.CreateTestMap();
        EntityCoordinates At(float x) => new(map.Grid.Owner, new Vector2(x, 0.5f));
        EntityUid user = default, target = default, fulton = default, beacon = default;

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < 12; x++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            user = entMan.SpawnAttachedTo("MobHuman", At(0.5f));
            target = entMan.SpawnAttachedTo("MobHuman", At(1.5f));
            beacon = entMan.SpawnAttachedTo("FultonBeacon", At(10.5f));
            fulton = entMan.SpawnAttachedTo("Fulton1", At(0.5f));
            var comp = entMan.GetComponent<FultonComponent>(fulton);
            comp.Beacon = beacon;
            comp.ApplyFultonDuration = TimeSpan.FromSeconds(0.2);
            comp.FultonDuration = TimeSpan.FromSeconds(1);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, fulton, checkActionBlocker: false), Is.True);

            if (condition is Condition.Dead or Condition.ComesTo)
                mobs.ChangeMobState(target, MobState.Dead);
            if (condition == Condition.Cuffed)
            {
                var cuffs = entMan.SpawnAttachedTo("Handcuffs", At(1.5f));
                entMan.System<SharedCuffableSystem>()
                    .TryAddNewCuffs(target, user, cuffs, entMan.GetComponent<CuffableComponent>(target));
            }
        });
        await server.WaitRunTicks(2);
        await server.WaitPost(() =>
            entMan.EventBus.RaiseLocalEvent(fulton, new AfterInteractEvent(user, fulton, target, At(1.5f), true)));
        await server.WaitRunTicks(pair.SecondsToTicks(0.5f));

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<FultonedComponent>(target), Is.EqualTo(condition != Condition.Able),
                $"The fulton went on the wrong person ({condition}).");
            if (condition == Condition.ComesTo)
                mobs.ChangeMobState(target, MobState.Alive);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(1.5f));

        await server.WaitAssertion(() =>
        {
            var gap = entMan.System<SharedTransformSystem>().GetWorldPosition(beacon)
                      - entMan.System<SharedTransformSystem>().GetWorldPosition(target);
            Assert.That(gap.Length() < 3f, Is.EqualTo(lifted), $"{condition}: {gap.Length():0.0} tiles from the beacon.");
            Assert.That(entMan.HasComponent<FultonedComponent>(target), Is.False, "The fulton is still attached.");

            foreach (var uid in new[] { user, target, fulton, beacon })
            {
                if (!entMan.Deleted(uid))
                    entMan.DeleteEntity(uid);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The critical count as helpless, and an able-bodied rider keeps a chair on the ground.</summary>
    [Test]
    public async Task RidersAndTheCritical()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var fultons = entMan.System<FultonSystem>();
            var person = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var chair = entMan.SpawnAttachedTo("ChairOfficeDark", map.GridCoords);
            Assert.That(fultons.WgRefusal(chair), Is.Null, "An empty chair was refused.");
            Assert.That(entMan.System<SharedBuckleSystem>().TryBuckle(person, person, chair,
                entMan.GetComponent<BuckleComponent>(person)), Is.True, "Precondition: they sit down.");
            Assert.That(fultons.WgRefusal(chair), Is.Not.Null, "A chair would lift its able-bodied sitter.");

            entMan.System<MobStateSystem>().ChangeMobState(person, MobState.Critical);
            Assert.That(fultons.WgRefusal(person), Is.Null, "Someone in critical condition was refused.");
            Assert.That(fultons.WgRefusal(chair), Is.Null, "A chair with a casualty in it was refused.");

            entMan.DeleteEntity(person);
            entMan.DeleteEntity(chair);
        });

        await pair.CleanReturnAsync();
    }
}
