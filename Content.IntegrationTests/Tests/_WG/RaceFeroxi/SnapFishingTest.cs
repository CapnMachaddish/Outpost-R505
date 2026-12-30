#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Farming;
using Content.Server._WG.RaceFeroxi.SnapFishing;
using Content.Server.Parallax;
using Content.Shared._WG.Fishing;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceFeroxi;

/// <summary>A shark that keeps still in a lake catches a plain fish with a well timed snap, once in a while.</summary>
[TestFixture]
[TestOf(typeof(WGSnapFishingSystem))]
public sealed class SnapFishingTest
{
    private static readonly ProtoId<BiomeTemplatePrototype> Biome = "WGArchipelago";
    private static readonly Vector2i Lake = new(100, 100);

    [Test]
    public async Task ASnapInTimeCatchesOnePlainFish()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var snaps = entMan.System<WGSnapFishingSystem>();
        var shark = await SpawnInLake(pair);

        await server.WaitAssertion(() =>
        {
            Assert.That(shark.Comp.ActionEntity, Is.Not.Null, "standing in a lake gave no action");
            Assert.That(shark.Comp.MinWait, Is.EqualTo(10f));
            Assert.That(shark.Comp.CatchWait, Is.EqualTo(TimeSpan.FromMinutes(2)));
            shark.Comp.MinWait = shark.Comp.MaxWait = 1f;
            Assert.That(snaps.TryWait(shark), Is.True);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(shark.Comp.Near, Is.True, "no fish came");
            var before = entMan.GetComponent<StaminaComponent>(shark).StaminaDamage;
            Assert.That(snaps.TrySnap(shark), Is.True);
            Assert.That(entMan.GetComponent<StaminaComponent>(shark).StaminaDamage, Is.EqualTo(before + 25f).Within(0.1f));

            var fish = entMan.System<SharedHandsSystem>().EnumerateHeld(shark.Owner).Single();
            var id = entMan.GetComponent<MetaDataComponent>(fish).EntityPrototype!.ID;
            var plain = server.ProtoMan.EnumeratePrototypes<WGFishTablePrototype>().SelectMany(table => table.Fish).Select(entry => entry.Id.Id);
            Assert.That(plain, Does.Contain(id));
            Assert.That(entMan.HasComponent<WGProduceQualityComponent>(fish), Is.False, "the catch has a quality");
            Assert.That(snaps.TryWait(shark), Is.False, "it can catch another one at once");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ASnapTooSoonOrTooLateOrAStepCatchesNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var snaps = entMan.System<WGSnapFishingSystem>();
        var shark = await SpawnInLake(pair);

        await server.WaitAssertion(() =>
        {
            Assert.That(snaps.TryWait(shark), Is.True);
            Assert.That(snaps.TrySnap(shark), Is.False, "it caught a fish that wasn't there");
            Assert.That(shark.Comp.Waiting, Is.False);

            Assert.That(snaps.TryWait(shark), Is.True);
            var mover = entMan.GetComponent<InputMoverComponent>(shark);
            mover.HeldMoveButtons = MoveButtons.Up;
            var step = new MoveInputEvent((shark.Owner, mover), MoveButtons.None);
            entMan.EventBus.RaiseLocalEvent(shark, ref step);
            Assert.That(shark.Comp.Waiting, Is.False, "it moved and still waits");
            mover.HeldMoveButtons = MoveButtons.None;

            shark.Comp.MinWait = shark.Comp.MaxWait = 0.5f;
            Assert.That(snaps.TryWait(shark), Is.True);
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(snaps.TrySnap(shark), Is.False, "the fish waited for it");
            Assert.That(entMan.System<SharedHandsSystem>().EnumerateHeld(shark.Owner), Is.Empty);

            var stamina = entMan.GetComponent<StaminaComponent>(shark);
            stamina.StaminaDamage = stamina.CritThreshold - 10f;
            Assert.That(snaps.TryWait(shark), Is.False, "it has the strength for a snap it can't pay");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Puts a shark in a shallow lake on a world with fish.</summary>
    internal static async Task<Entity<WGSnapFisherComponent>> SpawnInLake(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid shark = default;
        await server.WaitAssertion(() =>
        {
            entMan.System<BiomeSystem>().EnsurePlanet(map.MapUid, server.ProtoMan.Index(Biome), 20261223);
            var grid = entMan.GetComponent<MapGridComponent>(map.MapUid);
            var maps = entMan.System<SharedMapSystem>();
            var tile = new Tile(server.ResolveDependency<ITileDefinitionManager>()["WGLake"].TileId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -3; x <= 3; x++)
            {
                for (var y = -3; y <= 3; y++)
                {
                    tiles.Add((Lake + new Vector2i(x, y), tile));
                }
            }

            maps.SetTiles(map.MapUid, grid, tiles);
            shark = entMan.SpawnAttachedTo("MobFeroxi", maps.GridTileToLocal(map.MapUid, grid, Lake));
        });
        await pair.RunTicksSync(5);
        return (shark, entMan.GetComponent<WGSnapFisherComponent>(shark));
    }
}
