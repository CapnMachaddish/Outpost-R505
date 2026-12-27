#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.ShipCommand;
using Content.Server.Cargo.Systems;
using Content.Server.Ghost.Roles.Components;
using Content.Server.PowerCell;
using Content.Server.Silicons.Borgs;
using Content.Shared._CorvaxNext.Silicons.Borgs;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Lock;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.PowerCell;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Storage;
using Content.Shared.Whitelist;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>Every ship with an AI core carries a charged cyborg its AI can take over and pick a type for.</summary>
[TestFixture]
public sealed class WGAiShipCyborgTest
{
    private const string Gripper = "WGBorgModuleGripper";
    private const string Munitions = "WGBorgModuleMunitions";

    /// <summary>The ships with an AI core that a shipyard sells or a voucher redeems, and the cyborg each carries.</summary>
    private static readonly Dictionary<string, string> Ships = new()
    {
        ["WGScarab"] = "WGBorgAiShip",
        ["WFVrakritatat"] = "WGBorgAiShip",
        ["Arkansaw"] = "WGBorgAiShip",
        ["skelraak"] = "WGBorgAiShip",
        ["WGHorseshoeCrab"] = "WGBorgAiShip",
        ["Flyssa"] = "WGBorgAiShipTSF",
        ["Luda"] = "WGBorgAiShipTSF",
    };

    [Test]
    public async Task AiShipsCarryCyborgTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var loader = entMan.System<MapLoaderSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var stationAi = entMan.System<SharedStationAiSystem>();
        var links = entMan.System<WGAiRemoteLinkSystem>();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var (id, cyborg) in Ships)
                {
                    maps.CreateMap(out var mapId);
                    Assert.That(loader.TryLoadGrid(mapId, protoMan.Index<VesselPrototype>(id).ShuttlePath, out var grid), Is.True, $"{id} didn't load.");
                    var ship = grid!.Value.Owner;

                    var brains = new List<EntityUid>();
                    var cores = entMan.EntityQueryEnumerator<StationAiCoreComponent, TransformComponent>();
                    while (cores.MoveNext(out var core, out _, out var xform))
                    {
                        if (xform.GridUid == ship && stationAi.TryGetHeld(new Entity<StationAiCoreComponent?>(core, null), out var brain))
                            brains.Add(brain);
                    }

                    var borgs = new List<EntityUid>();
                    var remotes = entMan.EntityQueryEnumerator<AiRemoteControllerComponent, TransformComponent>();
                    while (remotes.MoveNext(out var remote, out _, out var xform))
                    {
                        if (xform.GridUid == ship)
                            borgs.Add(remote);
                    }

                    Assert.That(brains, Has.Count.EqualTo(1), $"{id} should have one AI core with an AI in it.");
                    Assert.That(borgs.Select(borg => entMan.GetComponent<MetaDataComponent>(borg).EntityPrototype?.ID),
                        Is.EqualTo(new[] { cyborg }), $"{id} should carry one cyborg for its AI.");

                    if (brains.Count == 1 && borgs.Count == 1)
                        Assert.That(links.CanReach(brains[0], borgs[0]), Is.True, $"The AI of {id} can't reach its cyborg.");

                    maps.DeleteMap(mapId);
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The cyborg waits with a full cell and no ghost role. It runs for the AI before it has a type, the AI can leave and come
    /// back without picking one, and once picked it keeps its name, its card and the AI's radio.
    /// </summary>
    [TestCase("PlayerStationAiVessel", "WGBorgAiShip", "medical")]
    [TestCase("PlayerStationAiTSFMC", "WGBorgAiShipTSF", "tsfmedical")]
    public async Task AiPicksShipCyborgTypeTest(string coreProto, string cyborgProto, string type)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var session = pair.Player!;
        var (brain, borg) = await SpawnShip(pair, coreProto, cyborgProto);
        var remotes = entMan.System<AiRemoteControlSystem>();
        var ui = entMan.System<SharedUserInterfaceSystem>();
        var name = string.Empty;
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            var chassis = entMan.GetComponent<BorgChassisComponent>(borg);
            Assert.That(entMan.HasComponent<AiRemoteBrainComponent>(chassis.BrainEntity), Is.True, "The brain slot should hold a network device.");
            Assert.That(entMan.GetComponent<BorgSwitchableTypeComponent>(borg).SelectedBorgType, Is.Null, "The cyborg already has a type.");
            Assert.That(entMan.HasComponent<GhostRoleComponent>(borg), Is.False, "The cyborg is offered as a ghost role.");
            Assert.That(entMan.HasComponent<GhostTakeoverAvailableComponent>(borg), Is.False);
            Assert.That(entMan.System<WGBorgIdCardSystem>().TryGetCard(borg, out _), Is.True, "Without a card the ship's owner can't let the cyborg in.");

            Assert.That(entMan.System<PowerCellSystem>().TryGetBatteryFromSlot(borg, out var battery), Is.True, "The cyborg has no cell.");
            Assert.That(entMan.GetComponent<PowerCellDrawComponent>(borg).Enabled, Is.False, "The cell drains with nobody in the cyborg.");
            Assert.That(battery!.CurrentCharge, Is.EqualTo(battery.MaxCharge).Within(0.01f));
            name = entMan.GetComponent<MetaDataComponent>(borg).EntityName;
        });

        for (var visit = 0; visit < 2; visit++)
        {
            await server.WaitPost(() => remotes.AiTakeControl(brain, borg));
            await pair.RunTicksSync(5);

            await server.WaitAssertion(() =>
            {
                Assert.That(session.AttachedEntity, Is.EqualTo(borg), "The AI never reached the cyborg.");
                Assert.That(entMan.System<ItemToggleSystem>().IsActivated(borg), Is.True, "The cyborg didn't start up for the AI.");
                Assert.That(entMan.GetComponent<BorgSwitchableTypeComponent>(borg).SelectTypeAction, Is.Not.Null, "The AI has no action to pick a type.");
                Assert.That(ui.IsUiOpen(borg, BorgSwitchableTypeUiKey.SelectBorgType, borg), Is.True, "The type window didn't open.");
            });

            if (visit > 0)
                break;

            // Closed without a pick, so that coming back has to open it again.
            await server.WaitPost(() =>
            {
                ui.CloseUi(borg, BorgSwitchableTypeUiKey.SelectBorgType, borg);
                entMan.EventBus.RaiseLocalEvent(borg, new ReturnMindIntoAiEvent { Performer = borg });
            });
            await pair.RunTicksSync(5);
            Assert.That(session.AttachedEntity, Is.EqualTo(brain), "The AI didn't get back to its core.");
        }

        await server.WaitPost(() => PickType(server, borg, type));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            AssertModules(server, borg, type);
            Assert.That(entMan.GetComponent<BorgChassisComponent>(borg).SelectedModule, Is.Not.Null, "The new modules aren't running.");
            Assert.That(entMan.GetComponent<MetaDataComponent>(borg).EntityName, Is.EqualTo(name), "Picking a type renamed the cyborg.");
            Assert.That(entMan.GetComponent<IntrinsicRadioTransmitterComponent>(borg).Channels,
                Is.EquivalentTo(entMan.GetComponent<IntrinsicRadioTransmitterComponent>(brain).Channels), "The AI lost its radio channels.");
            Assert.That(entMan.GetComponent<AiRemoteControllerComponent>(borg).AiHolder, Is.EqualTo(brain));

            var gripper = entMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities.Single(module => Proto(entMan, module) == Gripper);
            Assert.That(entMan.System<WGBorgIdCardSystem>().TryGetCard(borg, out var card), Is.True, "The cyborg lost its card.");
            Assert.That(entMan.System<SharedContainerSystem>().TryGetContainingContainer((card, null, null), out var stowed) && stowed.Owner == gripper,
                Is.True, "The gripper module didn't take the cyborg's card.");
        });

        await FreeClient(pair);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Every type a ship's cyborg can become has its own modules and the ship's, with its slots as free as any cyborg's, and
    /// with every module's tools out is worth no more than the ships' prices were raised for it.
    /// </summary>
    [TestCase("WGBorgAiShip", 2100)]
    [TestCase("WGBorgAiShipTSF", 6900)]
    public async Task EveryTypeStaysWithinItsPriceTest(string cyborgProto, int priced)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var pricing = entMan.System<PricingSystem>();
            Assert.That(server.ProtoMan.Index<EntityPrototype>(cyborgProto).TryComp<BorgSwitchableTypeComponent>(out var switchable, entMan.ComponentFactory));

            Assert.Multiple(() =>
            {
                foreach (var type in switchable!.TypeWhitelist)
                {
                    var borg = entMan.SpawnAttachedTo(cyborgProto, map.GridCoords);
                    PickType(server, borg, type);
                    AssertModules(server, borg, type);

                    // A module makes its tools the first time it is picked.
                    borgs.InstallAllModules(borg);
                    var modules = entMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities.ToArray();
                    foreach (var module in modules)
                    {
                        borgs.UnselectModule(borg);
                        borgs.SelectModule(borg, module);
                    }

                    Assert.That(pricing.GetPrice(borg), Is.LessThanOrEqualTo(priced), $"A {type} cyborg is worth more than the ships' prices were raised for it.");

                    // Taken out and left on the deck, the modules sell for no more either.
                    borgs.UnselectModule(borg);
                    var worth = modules.Sum(module => pricing.GetPrice(module));
                    foreach (var module in modules)
                        entMan.System<SharedContainerSystem>().TryRemoveFromContainer(module);
                    Assert.That(pricing.GetPrice(borg) + worth, Is.LessThanOrEqualTo(priced), $"A {type} cyborg is worth more in parts.");

                    foreach (var module in modules)
                        entMan.DeleteEntity(module);
                    entMan.DeleteEntity(borg);
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What a cyborg picks up with an unpriced module's tools keeps its worth.</summary>
    [Test]
    public async Task CollectedItemKeepsItsPriceTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var borg = entMan.SpawnAttachedTo("WGBorgAiShip", map.GridCoords);
            PickType(server, borg, "janitor");
            borgs.InstallAllModules(borg);

            var module = entMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities
                .Single(uid => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "BorgModuleCleaning");
            borgs.UnselectModule(borg);
            borgs.SelectModule(borg, module);

            var bag = entMan.System<SharedHandsSystem>().EnumerateHeld(borg).First(held => entMan.HasComponent<StorageComponent>(held));
            var item = entMan.SpawnAttachedTo("SheetSteel1", map.GridCoords);
            var container = entMan.System<SharedContainerSystem>().GetContainer(bag, StorageComponent.ContainerId);
            Assert.That(entMan.System<SharedContainerSystem>().Insert(item, container, force: true), Is.True);

            borgs.UnselectModule(borg);
            borgs.SelectModule(borg, module);
            Assert.That(entMan.HasComponent<WGBargainComponent>(item), Is.False, "What the cyborg collected lost its worth.");

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }
    /// <summary>An AI fits a network device to a new chassis with its cyborg's gripper, goes back to its core and takes the new cyborg.</summary>
    [Test]
    public async Task AiTakesCyborgItLinkedTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var session = pair.Player!;
        var (brain, borg) = await SpawnShip(pair, "PlayerStationAiVessel", "WGBorgAiShip");
        var remotes = entMan.System<AiRemoteControlSystem>();
        EntityUid built = default;
        await pair.RunTicksSync(5);

        await server.WaitPost(() => remotes.AiTakeControl(brain, borg));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            PickType(server, borg, "engineering");

            var containers = entMan.System<SharedContainerSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var interaction = entMan.System<SharedInteractionSystem>();
            var borgs = entMan.System<BorgSystem>();
            var grid = entMan.GetComponent<TransformComponent>(borg).GridUid!.Value;
            var beside = new EntityCoordinates(grid, 3.5f, 0.5f);

            built = entMan.SpawnAttachedTo("BorgChassisSelectable", beside);
            Assert.That(containers.Insert(entMan.SpawnAttachedTo("PowerCellMedium", beside), containers.GetContainer(built, "cell_slot"), force: true));
            entMan.System<LockSystem>().Unlock(built, null);
            Assert.That(entMan.System<SharedWiresSystem>().TogglePanel(built, entMan.GetComponent<WiresPanelComponent>(built), true));

            var gripper = entMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities.Single(module => Proto(entMan, module) == Gripper);
            borgs.UnselectModule(borg);
            borgs.SelectModule(borg, gripper);
            Assert.That(hands.TryDrop(borg, hands.EnumerateHeld(borg).Single(held => Proto(entMan, held) == "PowerCellSmallPrinted")));

            var device = entMan.SpawnAttachedTo("AiRemoteBrain", beside);
            var empty = hands.EnumerateHeld(borg).First(entMan.HasComponent<HandPlaceholderComponent>);
            interaction.RangedInteractDoBefore(borg, empty, device, beside, canReach: true);
            Assert.That(hands.IsHolding(borg, device, out var hand), "The AI's cyborg can't pick a network device up.");
            hands.TrySetActiveHand(borg, hand!.Name);
            interaction.InteractUsing(borg, device, built, beside, checkCanInteract: false, checkCanUse: false);
            Assert.That(entMan.GetComponent<BorgChassisComponent>(built).BrainEntity, Is.EqualTo(device), "The AI's cyborg can't fit a network device.");

            entMan.EventBus.RaiseLocalEvent(borg, new ReturnMindIntoAiEvent { Performer = borg });
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() => remotes.AiTakeControl(brain, built));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(built), "The AI can't take the cyborg it linked.");
            Assert.That(entMan.GetComponent<AiRemoteControllerComponent>(borg).AiHolder, Is.Null, "The AI drives two cyborgs.");
            PickType(server, built, "generic");
            Assert.That(entMan.GetComponent<BorgSwitchableTypeComponent>(built).SelectedBorgType?.Id, Is.EqualTo("generic"));
        });

        await FreeClient(pair);
        await pair.CleanReturnAsync();
    }

    /// <summary>An AI core with the player in it, and a cyborg on the same grid.</summary>
    private static async Task<(EntityUid Brain, EntityUid Borg)> SpawnShip(TestPair pair, string coreProto, string cyborgProto)
    {
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid brain = default, borg = default;

        await pair.Server.WaitAssertion(() =>
        {
            // Side by side: in one spot they would push each other off the grid, and out of the AI's reach.
            for (var x = 1; x < 5; x++)
                entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            var core = entMan.SpawnAttachedTo(coreProto, new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetHeld(new Entity<StationAiCoreComponent?>(core, null), out brain), "The core spawned empty.");
            borg = entMan.SpawnAttachedTo(cyborgProto, new EntityCoordinates(map.Grid, 2.5f, 0.5f));

            var minds = entMan.System<SharedMindSystem>();
            minds.WipeMind(pair.Player!.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId).Owner, brain);
        });

        return (brain, borg);
    }

    /// <summary>Takes the player out of the cyborg: a client still attached to one throws while the pair's cleanup deletes it.</summary>
    private static async Task FreeClient(TestPair pair)
    {
        await pair.Server.WaitPost(() => pair.Server.EntMan.System<SharedMindSystem>().WipeMind(pair.Player!.ContentData()?.Mind));
        await pair.RunTicksSync(5);
    }

    /// <summary>Picks a type with its first look, as the cyborg's own window does.</summary>
    private static void PickType(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid borg, string type)
    {
        var subtype = server.ProtoMan.EnumeratePrototypes<BorgSubtypePrototype>().First(proto => proto.ParentBorgType.Id == type);
        server.EntMan.EventBus.RaiseLocalEvent(borg, new BorgSelectTypeMessage(type, subtype.ID)
        {
            Actor = borg,
            UiKey = BorgSwitchableTypeUiKey.SelectBorgType,
        });
    }

    /// <summary>The cyborg has the type's modules and one munitions module, all allowed in it, and the type's usual spare slots.</summary>
    private static void AssertModules(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid borg, string type)
    {
        var entMan = server.EntMan;
        var proto = server.ProtoMan.Index<BorgTypePrototype>(type);
        var chassis = entMan.GetComponent<BorgChassisComponent>(borg);
        var modules = chassis.ModuleContainer.ContainedEntities;

        Assert.That(entMan.GetComponent<BorgSwitchableTypeComponent>(borg).SelectedBorgType?.Id, Is.EqualTo(type));
        Assert.That(modules.Select(module => Proto(entMan, module)),
            Is.EquivalentTo(proto.DefaultModules.Select(module => module.Id).Append(Munitions).Distinct()), $"A {type} cyborg has other modules.");
        Assert.That(chassis.MaxModules - modules.Count, Is.EqualTo(proto.ExtraModuleCount), $"A {type} cyborg has other spare slots.");

        var whitelists = entMan.System<EntityWhitelistSystem>();
        foreach (var module in modules)
            Assert.That(whitelists.IsWhitelistFail(chassis.ModuleWhitelist, module), Is.False, $"A {type} cyborg can't fit {Proto(entMan, module)} again.");
    }

    private static string? Proto(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
    }
}
