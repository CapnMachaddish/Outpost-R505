#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._WG.Cyborgs;
using Content.Server.Cargo.Systems;
using Content.Server.Ghost.Roles.Components;
using Content.Server.PowerCell;
using Content.Server.Silicons.Borgs;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.PowerCell;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>Every ship with an AI core carries a charged cyborg its AI can take over.</summary>
[TestFixture]
public sealed class WGAiShipCyborgTest
{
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
    /// The cyborg waits with a full cell and no ghost role, runs once the AI takes it, and with every module's tools out
    /// is worth no more than its ships' prices were raised for it.
    /// </summary>
    [TestCase("PlayerStationAiVessel", "WGBorgAiShip", 2100)]
    [TestCase("PlayerStationAiTSFMC", "WGBorgAiShipTSF", 6900)]
    public async Task AiTakesShipCyborgTest(string coreProto, string cyborgProto, int priced)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var minds = entMan.System<SharedMindSystem>();
        var session = pair.Player!;

        EntityUid brain = default;
        EntityUid borg = default;
        await server.WaitPost(() =>
        {
            // Side by side: in one spot they would push each other off the grid, and out of the AI's reach.
            for (var x = 1; x < 4; x++)
                entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            var core = entMan.SpawnAttachedTo(coreProto, new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetHeld(new Entity<StationAiCoreComponent?>(core, null), out brain), "The core spawned empty.");
            borg = entMan.SpawnAttachedTo(cyborgProto, new EntityCoordinates(map.Grid, 2.5f, 0.5f));
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            var chassis = entMan.GetComponent<BorgChassisComponent>(borg);
            Assert.That(entMan.HasComponent<AiRemoteBrainComponent>(chassis.BrainEntity), Is.True, "The brain slot should hold a network device.");
            Assert.That(chassis.ModuleCount, Is.GreaterThan(0), "The cyborg has no modules.");
            Assert.That(chassis.ModuleContainer.ContainedEntities.Any(module => entMan.GetComponent<MetaDataComponent>(module).EntityPrototype?.ID == "WGBorgModuleGripper"),
                Is.True, "The cyborg can't pick anything up.");
            Assert.That(entMan.HasComponent<GhostRoleComponent>(borg), Is.False, "The cyborg is offered as a ghost role.");
            Assert.That(entMan.HasComponent<GhostTakeoverAvailableComponent>(borg), Is.False);

            Assert.That(entMan.System<PowerCellSystem>().TryGetBatteryFromSlot(borg, out var battery), Is.True, "The cyborg has no cell.");
            Assert.That(entMan.GetComponent<PowerCellDrawComponent>(borg).Enabled, Is.False, "The cell drains with nobody in the cyborg.");
            Assert.That(battery!.CurrentCharge, Is.EqualTo(battery.MaxCharge).Within(0.01f));

            minds.WipeMind(session.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, brain);
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() => entMan.System<AiRemoteControlSystem>().AiTakeControl(brain, borg));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(borg), "The AI never reached the cyborg.");
            Assert.That(entMan.System<ItemToggleSystem>().IsActivated(borg), Is.True, "The cyborg didn't start up for the AI.");

            // A module makes its tools the first time it is picked.
            var borgs = entMan.System<BorgSystem>();
            foreach (var module in entMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities.ToArray())
            {
                borgs.UnselectModule(borg);
                borgs.SelectModule(borg, module);
            }

            Assert.That(entMan.System<PricingSystem>().GetPrice(borg), Is.LessThanOrEqualTo(priced),
                "The cyborg is worth more than its ships' prices were raised for it.");
        });

        // A client still attached to a cyborg throws while the pair's cleanup deletes it.
        await server.WaitPost(() => minds.WipeMind(session.ContentData()?.Mind));
        await pair.RunTicksSync(5);

        await pair.CleanReturnAsync();
    }
}
