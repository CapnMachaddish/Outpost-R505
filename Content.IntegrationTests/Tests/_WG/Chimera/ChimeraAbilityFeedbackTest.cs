#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client.Hands;
using Content.Client.Popups;
using Content.Client.UserInterface.Systems.Actions;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Chimera;
using Content.Server._WG.Planets;
using Content.Server.NPC.HTN;
using Content.Shared._WG.Chimera;
using Content.Shared._White.Actions.Events;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Chimera;

/// <summary>
/// Report 2898: a chimera sees which ability is selected and how long until it is ready, and is told why biomass won't
/// grow somewhere.
/// </summary>
[TestFixture]
public sealed class ChimeraAbilityFeedbackTest
{
    private const string Fleshbeast = "MobLetoferolHorror";
    private const string PlantBiomass = "ActionSpawnBiomassTile";
    private const string PlantWall = "ActionSpawnBiomassWall";
    private const string PlantPustule = "WGActionPlantFleshPustule";
    private const string BoneSpike = "ActionLetoferolSpike";
    private const string Biomass = "ChimeraFleshKudzu";

    [Test]
    public async Task SelectedAbilityIsFramedAndOnTheCursor()
    {
        await using var pair = await Connect();
        var client = pair.Client;
        await SpawnPlayer(pair);

        await client.WaitAssertion(() =>
        {
            var ui = client.ResolveDependency<IUserInterfaceManager>();
            var controller = ui.GetUIController<ActionUIController>();
            var actions = client.System<SharedActionsSystem>();
            Assert.That(client.ResolveDependency<IOverlayManager>().TryGetOverlay<ShowHandItemOverlay>(out var cursor), Is.True);

            foreach (var id in new[] { PlantBiomass, PlantWall, PlantPustule, BoneSpike })
            {
                var action = FindAction(client.EntMan, client.AttachedEntity!.Value, id);
                Assert.That(actions.TryGetActionData(action, out var data), Is.True);
                var button = Buttons(ui).Single(button => button.ActionId == action);

                Private(controller, "StartTargeting", action, data!);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(controller.SelectingTargetFor, Is.EqualTo(action));
                    Assert.That(button.HighlightRect.Visible, Is.True, $"{id}: the selected button has no frame.");
                    Assert.That(Buttons(ui).Count(other => other.HighlightRect.Visible), Is.EqualTo(1), $"{id}: another button is framed too.");
                    Assert.That(cursor!.IconOverride, Is.Not.Null, $"{id}: the cursor shows no icon.");
                }

                Private(controller, "StopTargeting");
                Assert.That(button.HighlightRect.Visible, Is.False, $"{id}: the frame stayed on after deselecting.");
            }
        });

        await Leave(pair);
    }

    [Test]
    public async Task PlantingStartsTheCooldownAndABlockedTileSaysWhy()
    {
        await using var pair = await Connect();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (chimera, grid) = await SpawnPlayer(pair);
        var target = new EntityCoordinates(grid, new Vector2(1.5f, 0.5f));
        var action = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            action = FindAction(entMan, chimera, PlantBiomass);
            Perform(pair, chimera, action, target);
            Assert.That(ActiveDoAfters(entMan, chimera), Is.EqualTo(1), "Planting on a free tile didn't start.");
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(CountBiomass(entMan), Is.EqualTo(1), "No biomass was planted.");
            Assert.That(server.System<SharedActionsSystem>().TryGetActionData(action, out var data), Is.True);
            Assert.That(data!.Cooldown?.End, Is.GreaterThan(server.ResolveDependency<IGameTiming>().CurTime), "Planting started no cooldown.");

            entMan.SpawnAttachedTo("WallSolid", target);
            Perform(pair, chimera, action, target);
            Assert.That(ActiveDoAfters(entMan, chimera), Is.Zero, "Planting started on a walled tile.");
        });
        await pair.RunTicksSync(5);

        await pair.Client.WaitAssertion(() =>
        {
            var blocked = pair.Client.ResolveDependency<ILocalizationManager>().GetString("wg-chimera-plant-blocked");
            Assert.That(pair.Client.System<PopupSystem>().WorldLabels.Select(label => label.Text), Does.Contain(blocked));
        });

        await Leave(pair);
    }

    [Test]
    public async Task BoneSpikeShowsItsRechargeAndStillFiresTwice()
    {
        await using var pair = await Connect();
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var (chimera, grid) = await SpawnPlayer(pair);
        var target = new EntityCoordinates(grid, new Vector2(8.5f, 0.5f));
        var action = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            action = FindAction(entMan, chimera, BoneSpike);
            Assert.That(entMan.GetComponent<WGActionRechargeComponent>(action).End, Is.Null, "A full gun shows a recharge.");
            Perform(pair, chimera, action, target);
            Assert.That(Shots(), Is.EqualTo(1), "The first spike didn't fire.");
        });
        await pair.RunSeconds(1);

        await client.WaitAssertion(() =>
        {
            var clientAction = FindAction(client.EntMan, client.AttachedEntity!.Value, BoneSpike);
            var shown = client.EntMan.GetComponent<WGActionRechargeComponent>(clientAction);
            Assert.That(shown.End - shown.Start, Is.EqualTo(TimeSpan.FromSeconds(5)), "The client doesn't know the recharge.");

            var button = Buttons(client.ResolveDependency<IUserInterfaceManager>()).Single(button => button.ActionId == clientAction);
            Assert.That(button.Cooldown.Visible, Is.True, "The button shows no recharge.");
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<SharedActionsSystem>().TryGetActionData(action, out var data), Is.True);
            Assert.That(data!.Cooldown, Is.Null, "The recharge blocks the second spike.");
            Perform(pair, chimera, action, target);
            Assert.That(Shots(), Is.Zero, "The second spike didn't fire while the first recharged.");
        });
        await pair.RunSeconds(11);

        await server.WaitAssertion(() =>
        {
            Assert.That(Shots(), Is.EqualTo(2));
            Assert.That(entMan.GetComponent<WGActionRechargeComponent>(action).End, Is.Null, "A full gun still shows a recharge.");
        });

        await Leave(pair);
        return;

        int? Shots()
        {
            var gun = entMan.GetComponent<ActionGunComponent>(chimera).Gun;
            return entMan.GetComponent<BasicEntityAmmoProviderComponent>(gun!.Value).Count;
        }
    }

    [Test]
    public async Task PlanetGroundAndAFullHullAreRefused()
    {
        await using var pair = await PoolManager.GetServerClient();
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        await LayTiles(pair, layers[0], new Vector2i(-8, -8), new Vector2i(20, 20));
        var planet = MapId.Nullspace;
        await pair.Server.WaitPost(() => planet = pair.Server.EntMan.GetComponent<TransformComponent>(layers[0]).MapID);
        var hull = await BuildDebris(pair, planet, 7);
        await MapInitHull(pair, hull);
        var server = pair.Server;
        var entMan = server.EntMan;
        var deck = new EntityCoordinates(hull, new Vector2(3.5f));
        var ground = new EntityCoordinates(layers[0], new Vector2(-5.5f));

        await server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Reason(Biomass, ground), Is.EqualTo("wg-chimera-plant-terrain"));
                Assert.That(Reason("WallMeat", ground), Is.Null, "A flesh wall may stand on planet ground.");
                Assert.That(Reason(Biomass, deck), Is.Null, "Biomass was refused a free deck.");
            }

            var corner = new EntityCoordinates(hull, new Vector2(2.5f));
            for (var i = 0; i < WGPlanetBiomassSystem.MaxHullBiomass; i++)
            {
                var extra = entMan.SpawnAttachedTo(Biomass, corner);
                entMan.RunMapInit(extra, entMan.GetComponent<MetaDataComponent>(extra));
            }

            Assert.That(Reason(Biomass, deck), Is.EqualTo("wg-chimera-plant-full"));
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
        return;

        string? Reason(string entity, EntityCoordinates at)
        {
            Assert.That(server.ProtoMan.Index<EntityPrototype>(PlantBiomass).TryComp<WorldTargetActionComponent>(out var action, entMan.ComponentFactory), Is.True);
            var place = (PlaceTileEntityEvent) action!.Event!;
            return server.System<WGChimeraPlantSystem>().Reason(at, entity, place.BlockedCollisionLayer, place.BlockedCollisionMask)?.Id;
        }
    }

    private static async Task<TestPair> Connect()
    {
        return await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false, Dirty = true });
    }

    /// <summary>Puts the player in a fleshbeast on a strip of plating.</summary>
    private static async Task<(EntityUid Chimera, EntityUid Grid)> SpawnPlayer(TestPair pair)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var chimera = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = -2; x < 10; x++)
            {
                for (var y = -2; y < 3; y++)
                    server.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(plating));
            }

            chimera = server.EntMan.SpawnAttachedTo(Fleshbeast, new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f)));
            server.EntMan.RemoveComponent<HTNComponent>(chimera);
            server.PlayerMan.SetAttachedEntity(pair.Player!, chimera);
        });
        await pair.RunSeconds(1);

        return (chimera, map.Grid.Owner);
    }

    private static async Task Leave(TestPair pair)
    {
        await pair.Server.WaitPost(() => pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    private static EntityUid FindAction(IEntityManager entMan, EntityUid user, string prototype)
    {
        return entMan.GetComponent<ActionsComponent>(user).Actions
            .Single(action => entMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == prototype);
    }

    private static void Perform(TestPair pair, EntityUid user, EntityUid action, EntityCoordinates target)
    {
        var actions = pair.Server.System<SharedActionsSystem>();
        Assert.That(actions.TryGetActionData(action, out var data), Is.True);
        var ev = (WorldTargetActionEvent) data!.BaseEvent!;
        ev.Target = target;
        actions.PerformAction(user, null, action, data, ev, pair.Server.ResolveDependency<IGameTiming>().CurTime, predicted: false);
    }

    private static int ActiveDoAfters(IEntityManager entMan, EntityUid user)
    {
        return entMan.TryGetComponent(user, out DoAfterComponent? comp)
            ? comp.DoAfters.Values.Count(doAfter => !doAfter.Completed && !doAfter.Cancelled)
            : 0;
    }

    private static int CountBiomass(IEntityManager entMan)
    {
        var count = 0;
        var query = entMan.EntityQueryEnumerator<WGPlanetBiomassRestrictionComponent>();
        while (query.MoveNext(out _, out _))
            count++;

        return count;
    }

    private static IEnumerable<ActionButton> Buttons(IUserInterfaceManager ui)
    {
        return ui.GetActiveUIWidget<ActionsBar>().ActionsContainer.GetButtons();
    }

    private static void Private(ActionUIController controller, string method, params object[] args)
    {
        typeof(ActionUIController).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(controller, args);
    }
}
