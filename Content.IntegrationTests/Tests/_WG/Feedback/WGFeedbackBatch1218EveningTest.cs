#nullable enable
using System.Numerics;
using Content.Server._WG.Drydock;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Construction;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Events;
using Robust.Server.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Player reports from the evening 2026-12-18 feedback export.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1218EveningTest
{
    /// <summary>Reports 2436, 2437: taking a smart storage apart drops what is in it.</summary>
    [TestCase("SmartArmoryStorage", "WeaponPistolMk58")]
    [TestCase("SmartFridge", "Beaker")]
    public async Task SmartStorageDropsItsContents(string storage, string item)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var containers = server.System<ContainerSystem>();
            var machine = em.SpawnAttachedTo(storage, map.GridCoords);
            var stored = em.SpawnAttachedTo(item, map.GridCoords);
            Assert.That(containers.Insert(stored, containers.GetContainer(machine, "smart_fridge_inventory")));

            em.EventBus.RaiseLocalEvent(machine, new MachineDeconstructedEvent());
            Assert.That(containers.IsEntityInContainer(stored), Is.False, $"{item} is still in the {storage}.");
            Assert.That(em.GetComponent<TransformComponent>(stored).ParentUid, Is.EqualTo(map.Grid.Owner));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2439: a helm can dock with a drydock, which can't be piloted, but not with any other such grid.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task HelmsDockWithTheDrydock(bool visitors)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        (EntityUid Grid, EntityUid Dock) ship = default, yard = default;
        EntityUid helm = default;

        await pair.Server.WaitAssertion(() =>
        {
            // Two decks 0.1 m apart, their ports facing each other across the gap.
            ship = Deck(new Vector2(500f, 500f), 0, new Vector2(-1f, 0f));
            yard = Deck(new Vector2(500f - 3.1f, 500f), 2, new Vector2(1f, 0f));
            helm = em.SpawnAttachedTo("ComputerShuttle", new EntityCoordinates(ship.Grid, new Vector2(2.5f, 0.5f)));
            em.EnsureComponent<PreventPilotComponent>(yard.Grid);
            if (visitors)
                em.EnsureComponent<WGVisitorDocksComponent>(yard.Grid);
        });
        await pair.RunTicksSync(5);

        await pair.Server.WaitAssertion(() =>
        {
            var ours = em.GetComponent<DockingComponent>(ship.Dock);
            Assert.That(em.System<DockingSystem>().CanDock((ship.Dock, ours), (yard.Dock, em.GetComponent<DockingComponent>(yard.Dock))),
                "The ports don't line up, so the test proves nothing.");
            em.EventBus.RaiseLocalEvent(helm, new DockRequestMessage
            {
                DockEntity = em.GetNetEntity(ship.Dock),
                TargetDockEntity = em.GetNetEntity(yard.Dock),
                Actor = helm,
            });
            Assert.That(ours.DockedWith, Is.EqualTo(visitors ? yard.Dock : (EntityUid?) null));
        });

        await pair.CleanReturnAsync();
        return;

        (EntityUid Grid, EntityUid Dock) Deck(Vector2 at, int dockTile, Vector2 facing)
        {
            var maps = em.System<SharedMapSystem>();
            var xforms = em.System<SharedTransformSystem>();
            var grid = maps.CreateGridEntity(map.MapId);
            for (var x = 0; x < 3; x++)
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            xforms.SetWorldPosition(grid.Owner, at);
            var dock = em.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(grid.Owner, new Vector2(dockTile + 0.5f, 0.5f)));
            xforms.SetLocalRotation(dock, facing.ToWorldAngle());
            return (grid.Owner, dock);
        }
    }
}
