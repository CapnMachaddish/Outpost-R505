#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._Mono.FireControl.UI;
using Content.Client._WG.CombatConsole;
using Content.Server._Mono.FireControl;
using Content.Server._WG.CombatConsole;
using Content.Server.Power.Components;
using Content.Shared._Mono.FireControl;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.CombatConsole;

/// <summary>The gunnery console counts down long waits between shots and shows the ship's own motion.</summary>
[TestFixture]
public sealed class WGGunneryWaitAndMotionTest
{
    [Test]
    public async Task OnlyLongWaitsAreSentAndTheyStayUntilTheyEnd()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var timing = server.ResolveDependency<IGameTiming>();
        EntityUid consoleUid = default, slow = default, quick = default;
        var until = TimeSpan.Zero;

        await server.WaitAssertion(() =>
        {
            consoleUid = em.SpawnAttachedTo("ComputerGunneryConsole", map.GridCoords);
            em.GetComponent<ApcPowerReceiverComponent>(consoleUid).NeedsPower = false;
            em.GetComponent<ApcPowerReceiverComponent>(consoleUid).Powered = true;
            var serverUid = em.SpawnAttachedTo(null, map.GridCoords);
            var link = em.AddComponent<FireControlServerComponent>(serverUid);
            link.ConnectedGrid = map.Grid.Owner;
            link.Consoles.Add(consoleUid);
            em.GetComponent<FireControlConsoleComponent>(consoleUid).ConnectedServer = serverUid;

            slow = Weapon(3);
            quick = Weapon(1);
            until = em.GetComponent<GunComponent>(slow).NextFire;

            var state = State();
            Assert.That(state, Is.EquivalentTo(new[] { new KeyValuePair<NetEntity, TimeSpan>(em.GetNetEntity(slow), until) }),
                "Only the weapon with a long wait is listed.");

            EntityUid Weapon(double wait)
            {
                var uid = em.SpawnAttachedTo(null, map.GridCoords);
                em.AddComponent<GunComponent>(uid).NextFire = timing.CurTime + TimeSpan.FromSeconds(wait);
                em.AddComponent<FireControllableComponent>(uid);
                link.Controlled.Add(uid);
                return uid;
            }
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(until - timing.CurTime, Is.LessThan(WGCombatConsoleSystem.LongWait));
            Assert.That(State(), Does.ContainKey(em.GetNetEntity(slow)), "A listed wait stays until it ends, so the count reaches zero.");
        });

        await pair.RunSeconds(2f);
        await server.WaitAssertion(() => Assert.That(State(), Is.Empty, "The weapon is ready."));
        await pair.CleanReturnAsync();

        Dictionary<NetEntity, TimeSpan> State() => em.System<WGCombatConsoleSystem>()
            .GetState(consoleUid, em.GetComponent<FireControlConsoleComponent>(consoleUid)).NextShots;
    }

    [Test]
    public async Task TheWindowShowsTheWaitAndTheShipsMotion()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await pair.Client.WaitAssertion(() =>
        {
            var em = pair.Client.EntMan;
            var maps = pair.Client.System<SharedMapSystem>();
            var physics = pair.Client.System<SharedPhysicsSystem>();
            var timing = pair.Client.ResolveDependency<IGameTiming>();
            maps.CreateMap(out var mapId);
            var ship = maps.CreateGridEntity(mapId).Owner;
            var console = em.SpawnAttachedTo(null, new EntityCoordinates(ship, Vector2.Zero));
            // The hull has no tiles, so the console moved off it onto the map as it spawned. Put it back, to stay.
            em.GetComponent<TransformComponent>(console).GridTraversal = false;
            pair.Client.System<SharedTransformSystem>().SetCoordinates(console, new EntityCoordinates(ship, Vector2.Zero));
            physics.SetBodyType(ship, BodyType.Dynamic);
            physics.SetLinearVelocity(ship, new Vector2(3f, 4f), wakeBody: false);

            using var window = new FireControlWindow();
            var gauges = Tree(window).Single(control => control.Name == "WgGunneryMotion").Children.OfType<WGGlassGauge>().ToArray();
            Assert.That(gauges, Has.Length.EqualTo(4));
            Assert.That(gauges[0].Reading.Value, Is.Null, "Without a ship the gauges show no signal.");

            var weapon = new FireControllableEntry(new NetEntity(910), default, "Battery", 6, true);
            var at = em.GetNetCoordinates(new EntityCoordinates(console, Vector2.Zero));
            var state = new FireControlConsoleBoundInterfaceState(true, new[] { weapon }, new NavInterfaceState(250, at, Angle.Zero, new(), default));
            state.Combat.NextShots[weapon.NetEntity] = timing.CurTime + TimeSpan.FromSeconds(12);
            window.UpdateStatus(state);

            Assert.That(gauges[0].Reading.Value, Is.EqualTo(5).Within(0.01), "Speed");
            Assert.That(gauges[2].Reading.Value, Is.EqualTo(4).Within(0.01), "Forward drift");
            Assert.That(gauges[3].Reading.Value, Is.EqualTo(3).Within(0.01), "Sideways drift");
            Assert.That(gauges.All(gauge => gauge.MouseFilter == Control.MouseFilterMode.Ignore), Is.True, "The gauges are to read only.");

            var row = Tree(window).OfType<WGWeaponRow>().Single();
            Assert.That(row.Reading.Text, Does.StartWith(Loc.GetString("wg-weapon-supply-wait", ("seconds", 12), ("supply", ""))));
            Assert.That(row.Reading.Value, Is.EqualTo(6), "The bar still shows the supply.");

            state.Combat.NextShots[weapon.NetEntity] = timing.CurTime - TimeSpan.FromSeconds(1);
            Assert.That(row.Reading.Text, Does.Not.Contain(Loc.GetString("wg-weapon-supply-wait", ("seconds", 0), ("supply", ""))));

            window.Close();
            maps.DeleteMap(mapId);
        });
        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> Tree(Control root)
    {
        yield return root;
        foreach (var child in root.Children)
        foreach (var nested in Tree(child))
            yield return nested;
    }
}
