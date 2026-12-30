#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client._Lua.AmmoLoader.UI;
using Content.IntegrationTests.Pair;
using Content.Server._Lua.AmmoLoader;
using Content.Server._Mono.AmmoLoader;
using Content.Shared._Lua.AmmoLoader;
using Content.Shared._Mono.AmmoLoader;
using Content.Shared._WG.AmmoLoader;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DeviceLinking;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.AmmoLoader;

/// <summary>
/// The ammo loader's part-used magazines, sorting and live counts (suggestion 2738).
/// </summary>
[TestFixture]
[TestOf(typeof(WGAmmoLoaderMagazines))]
public sealed class AmmoLoaderPartUsedTest
{
    private const string Loader = "AmmoLoader";
    private const string Turret = "WeaponTurretAK570";

    /// <summary>A magazine of 600 rounds, which the turret takes and does not start with.</summary>
    private const string Magazine = "Magazine57mmSmart";
    private const int Capacity = 600;

    /// <summary>A linked signal, as auto-feed, loads the part-used magazine though a full one was stored on each side of it.</summary>
    [Test]
    public async Task LinkedLoadTakesPartUsedFirst()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entities = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var (loader, turret) = Link(entities, map.GridCoords);
            var first = Store(entities, loader, map.GridCoords, 0);
            var partUsed = Store(entities, loader, map.GridCoords, 100);
            var last = Store(entities, loader, map.GridCoords, 0);

            Assert.That(entities.System<AmmoLoaderSystem>().TryTransferAmmoTo(loader, turret));
            Assert.Multiple(() =>
            {
                Assert.That(Loaded(entities, turret), Is.EqualTo(partUsed));
                Assert.That(loader.Comp.Container.ContainedEntities, Does.Contain(first).And.Contain(last));
            });

            // With none part-used left, the one stored longest goes in.
            entities.DeleteEntity(partUsed);
            Assert.That(entities.System<AmmoLoaderSystem>().TryTransferAmmoTo(loader, turret));
            Assert.That(Loaded(entities, turret), Is.EqualTo(first));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The tile dragged onto a turret, or unloaded, decides which kind of magazine moves.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task TileDecidesWhichMagazine(bool wantPartUsed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entities = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var (loader, turret) = Link(entities, map.GridCoords);
            // The unwanted kind is stored first, where the old search would find it.
            var other = Store(entities, loader, map.GridCoords, wantPartUsed ? 0 : 100);
            var wanted = Store(entities, loader, map.GridCoords, wantPartUsed ? 100 : 0);
            var actor = entities.SpawnAttachedTo("MobHuman", map.GridCoords);

            Send(entities, loader, actor, new AmmoLoaderLoadTurretMessage(entities.GetNetEntity(turret), Magazine, wantPartUsed));
            Assert.That(Loaded(entities, turret), Is.EqualTo(wanted), "The wrong tile's magazine was loaded.");

            Send(entities, loader, actor, new AmmoLoaderLoadTurretMessage(entities.GetNetEntity(turret), Magazine, wantPartUsed));
            Assert.That(Loaded(entities, turret), Is.EqualTo(wanted), "An empty tile loaded the other kind.");

            wanted = Store(entities, loader, map.GridCoords, wantPartUsed ? 100 : 0);
            Send(entities, loader, actor, new AmmoLoaderUnloadOneMessage(Magazine, partUsed: wantPartUsed));
            Assert.Multiple(() =>
            {
                Assert.That(loader.Comp.Container.ContainedEntities, Does.Not.Contain(wanted), "The tile's magazine wasn't unloaded.");
                Assert.That(loader.Comp.Container.ContainedEntities, Does.Contain(other), "The other kind was unloaded.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The state counts part-used magazines apart, and follows a turret firing while the window is open.</summary>
    [Test]
    public async Task OpenWindowFollowsTheTurret()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entities = server.EntMan;
        var ui = entities.System<UserInterfaceSystem>();

        Entity<AmmoLoaderComponent> loader = default;
        AmmoLoaderBoundUserInterfaceState before = default!;
        await server.WaitAssertion(() =>
        {
            (loader, var turret) = Link(entities, map.GridCoords);
            var loaded = Store(entities, loader, map.GridCoords, 0);
            Assert.That(entities.System<AmmoLoaderSystem>().TryTransferAmmoTo(loader, turret));
            Assert.That(Loaded(entities, turret), Is.EqualTo(loaded));
            Store(entities, loader, map.GridCoords, 0);
            Store(entities, loader, map.GridCoords, 100);

            var user = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(ui.TryOpenUi(loader.Owner, AmmoLoaderUiKey.Key, user));
            before = State(ui, loader);
            var tiles = before.Groups.Where(g => g.PrototypeId == Magazine).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(tiles.Single(g => g.IsPartUsed).Count, Is.EqualTo(Capacity - 100));
                Assert.That(tiles.Single(g => !g.IsPartUsed).Count, Is.EqualTo(Capacity));
                Assert.That(before.LinkedTurrets.Single().AmmoCount, Is.EqualTo(Capacity));
            });

            Use(entities, loaded, 5);
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(loader.Owner, AmmoLoaderUiKey.Key), "The window closed by itself.");
            before = State(ui, loader);
            Assert.That(before.LinkedTurrets.Single().AmmoCount, Is.EqualTo(Capacity - 5), "The open window's count is stale.");
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() => Assert.That(State(ui, loader), Is.SameAs(before), "A refresh that changed nothing was sent."));
        await pair.CleanReturnAsync();
    }

    /// <summary>Tiles sort by name and by rounds, part-used right after full and empty last, and the pick outlives the window.</summary>
    [Test]
    public async Task WindowSortsAndHoldsUpdatesDuringADrag()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var loc = client.ResolveDependency<ILocalizationManager>();

        await client.WaitAssertion(() =>
        {
            const string big = "Magazine35mmHE"; // 25x170mm HE
            const string small = "Magazine57mmSmart"; // 40x360mm HMNG
            var state = new AmmoLoaderBoundUserInterfaceState(new List<AmmoLoaderInventoryGroup>
            {
                new(small, 1, isEmpty: true),
                new(small, 50, isPartUsed: true),
                new(small, 600),
                new(big, 100),
            }, new List<AmmoLoaderLinkedTurret>(), 750, 2000, 8);

            var window = new AmmoLoaderWindow();
            var part = loc.GetString("wg-ammo-loader-part-used-tile", ("count", 50));
            var empty = loc.GetString("ammo-loader-window-empty");
            try
            {
                window.OpenCentered();
                window.UpdateState(state);
                Assert.That(Counts(window), Is.EqualTo(new[] { "x100", "x600", part, empty }), "Not sorted by name to start with.");

                Pick(window, 1);
                Assert.That(Counts(window), Is.EqualTo(new[] { "x600", part, "x100", empty }), "Most rounds first.");
                Pick(window, 2);
                Assert.That(Counts(window), Is.EqualTo(new[] { "x100", "x600", part, empty }), "Fewest rounds first.");
                Pick(window, 1);

                // An update waits while a tile is held, and shows once it is let go.
                var held = typeof(AmmoLoaderWindow).GetField("_dragMouseHeld", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var tile = Grid(window).GetChild(0);
                held.SetValue(window, true);
                var changed = new AmmoLoaderBoundUserInterfaceState(new List<AmmoLoaderInventoryGroup> { new(big, 90) },
                    new List<AmmoLoaderLinkedTurret>(), 90, 2000, 8);
                window.UpdateState(changed);
                Assert.That(Grid(window).GetChild(0), Is.SameAs(tile), "The tiles were rebuilt under a drag.");
                held.SetValue(window, false);
                typeof(AmmoLoaderWindow).GetMethod("ApplyHeldState", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
                Assert.That(Counts(window), Is.EqualTo(new[] { "x90" }), "The update held back was lost.");

                tile = Grid(window).GetChild(0);
                window.UpdateState(new AmmoLoaderBoundUserInterfaceState(new List<AmmoLoaderInventoryGroup> { new(big, 90) },
                    new List<AmmoLoaderLinkedTurret>(), 90, 2000, 8));
                Assert.That(Grid(window).GetChild(0), Is.SameAs(tile), "An unchanged state rebuilt the tiles.");
                window.Close();

                window = new AmmoLoaderWindow();
                Assert.That(window.FindControl<OptionButton>("StorageSort").SelectedId, Is.EqualTo(1), "The order wasn't remembered.");
            }
            finally
            {
                Pick(window, 0);
                window.Close();
            }
        });

        await pair.CleanReturnAsync();
    }

    private static (Entity<AmmoLoaderComponent> Loader, EntityUid Turret) Link(IEntityManager entities, EntityCoordinates at)
    {
        var turret = entities.SpawnAttachedTo(Turret, at);
        var loader = entities.SpawnAttachedTo(Loader, at);
        if (!entities.GetComponent<TransformComponent>(loader).Anchored)
            entities.System<SharedTransformSystem>().AnchorEntity(loader);

        entities.System<SharedDeviceLinkSystem>().SaveLinks(null, loader, turret,
            new List<(string, string)> { ("AmmoLoaderLoad", "SpaceArtilleryLoad") });
        return ((loader, entities.GetComponent<AmmoLoaderComponent>(loader)), turret);
    }

    /// <summary>Puts a magazine in the loader with some of its rounds gone.</summary>
    private static EntityUid Store(IEntityManager entities, Entity<AmmoLoaderComponent> loader, EntityCoordinates at, int used)
    {
        var magazine = entities.SpawnAttachedTo(Magazine, at);
        Assert.That(entities.GetComponent<BallisticAmmoProviderComponent>(magazine).Count, Is.EqualTo(Capacity));
        if (used > 0)
            Use(entities, magazine, used);

        Assert.That(entities.System<SharedContainerSystem>().Insert(magazine, loader.Comp.Container));
        return magazine;
    }

    private static void Use(IEntityManager entities, EntityUid magazine, int rounds)
    {
        var taken = new List<(EntityUid? Entity, IShootable Shootable)>();
        var ev = new TakeAmmoEvent(rounds, taken, entities.GetComponent<TransformComponent>(magazine).Coordinates, null);
        entities.EventBus.RaiseLocalEvent(magazine, ev);
        Assert.That(taken, Has.Count.EqualTo(rounds));
        foreach (var (round, _) in taken)
        {
            if (round is { } uid)
                entities.DeleteEntity(uid);
        }
    }

    private static EntityUid? Loaded(IEntityManager entities, EntityUid turret)
    {
        return entities.GetComponent<ItemSlotsComponent>(turret).Slots["gun_magazine"].Item;
    }

    private static void Send<T>(IEntityManager entities, EntityUid loader, EntityUid actor, T message) where T : BoundUserInterfaceMessage
    {
        message.Actor = actor;
        message.UiKey = AmmoLoaderUiKey.Key;
        entities.EventBus.RaiseLocalEvent(loader, message);
    }

    private static AmmoLoaderBoundUserInterfaceState State(UserInterfaceSystem ui, EntityUid loader)
    {
        Assert.That(ui.TryGetUiState<AmmoLoaderBoundUserInterfaceState>(loader, AmmoLoaderUiKey.Key, out var state));
        return state!;
    }

    private static GridContainer Grid(AmmoLoaderWindow window)
    {
        return window.FindControl<GridContainer>("AmmoGrid");
    }

    /// <summary>The count on each tile, in order; the placeholders after them have none.</summary>
    private static List<string> Counts(AmmoLoaderWindow window)
    {
        return Grid(window).Children
            .Select(tile => Labels(tile).FirstOrDefault(l => l.Parent is LayoutContainer)?.Text)
            .OfType<string>()
            .ToList();
    }

    private static IEnumerable<Label> Labels(Control root)
    {
        return root.Children.SelectMany(c => c is Label label ? new[] { label } : Labels(c));
    }

    /// <summary>Raises the dropdown's pick the way a click on its popup does.</summary>
    private static void Pick(AmmoLoaderWindow window, int order)
    {
        var button = window.FindControl<OptionButton>("StorageSort");
        var picked = (Action<OptionButton.ItemSelectedEventArgs>?) typeof(OptionButton)
            .GetField(nameof(OptionButton.OnItemSelected), BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(button);
        picked!.Invoke(new OptionButton.ItemSelectedEventArgs(order, button));
    }
}
