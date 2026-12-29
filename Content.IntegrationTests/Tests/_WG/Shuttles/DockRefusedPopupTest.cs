#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.ShipPa;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Mono.Shuttles;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Shuttles;

/// <summary>A helm that refuses to dock says so to the player who pressed Dock.</summary>
[TestFixture]
[TestOf(typeof(DockingSystem))]
public sealed class DockRefusedPopupTest
{
    public enum Refusal
    {
        TooFar,
        NoTarget,
        NobodyMayPilot,
        ReceiveOnly,
        PortOfAnotherShip,
    }

    [Test]
    public async Task RefusedDockTellsThePlayer([Values] Refusal refusal)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var observer = pair.Client.System<ShipPaFeedbackObserver>();
        var message = string.Empty;
        EntityUid helm = default, ours = default, theirs = default;

        await server.WaitPost(() =>
        {
            message = server.ResolveDependency<ILocalizationManager>().GetString("shuttle-console-dock-fail");
            (ours, helm) = Build(new Vector2(500f, 500f));
            (theirs, _) = Build(new Vector2(520f, 500f));
        });
        await pair.RunTicksSync(5);
        observer.CursorPopups.Clear();

        await server.WaitAssertion(() =>
        {
            var grid = em.GetComponent<TransformComponent>(helm).GridUid!.Value;
            var user = em.SpawnAttachedTo(null, new EntityCoordinates(grid, new Vector2(1.5f, 0.5f)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            if (refusal == Refusal.NobodyMayPilot)
                em.EnsureComponent<PreventPilotComponent>(grid);
            if (refusal == Refusal.ReceiveOnly)
                em.GetComponent<DockingComponent>(ours).ReceiveOnly = true;

            var swapped = refusal == Refusal.PortOfAnotherShip;
            em.EventBus.RaiseLocalEvent(helm, new DockRequestMessage
            {
                DockEntity = em.GetNetEntity(swapped ? theirs : ours),
                TargetDockEntity = refusal == Refusal.NoTarget ? NetEntity.Invalid : em.GetNetEntity(swapped ? ours : theirs),
                Actor = user,
                UiKey = ShuttleConsoleUiKey.Key,
            });
            Assert.That(em.GetComponent<DockingComponent>(ours).Docked, Is.False);
        });
        await pair.RunTicksSync(10);

        Assert.That(observer.CursorPopups.Count(popup => popup.Message == message), Is.EqualTo(1));

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();

        // A three-tile deck with a port and a helm.
        (EntityUid Dock, EntityUid Helm) Build(Vector2 at)
        {
            var maps = em.System<SharedMapSystem>();
            var grid = maps.CreateGridEntity(map.MapId);
            for (var x = 0; x < 3; x++)
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            em.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, at);
            return (em.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(grid.Owner, new Vector2(0.5f, 0.5f))),
                em.SpawnAttachedTo("ComputerShuttle", new EntityCoordinates(grid.Owner, new Vector2(2.5f, 0.5f))));
        }
    }
}
