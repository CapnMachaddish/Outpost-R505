#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.Server._WG.AiStations;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.Administration.Managers;
using Content.Server.Silicons.Borgs;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.AiStations;
using Content.Shared.ActionBlocker;
using Content.Shared.APC;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Events;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Power.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.UserInterface;
using Content.Shared.VendingMachines;
using Content.Shared.Verbs;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using static Content.IntegrationTests.Tests._WG.Cyborgs.WGAiTestHelpers;

namespace Content.IntegrationTests.Tests._WG.AiStations;

/// <summary>What an AI works on a station that isn't its own.</summary>
[TestFixture]
[TestOf(typeof(WGAiStationSystem))]
public sealed class WGAiStationTest
{
    [Test]
    public async Task OnlyAnAlignedAiWorksAFactionStationTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var admins = server.ResolveDependency<IAdminManager>();
        // Local logins are admins otherwise, and a station refuses no admin.
        await server.WaitPost(() => server.CfgMan.SetCVar(CCVars.ConsoleLoginLocal, false));
        var players = await server.AddDummySessions(3);
        var station = map.Grid.Owner;
        EntityUid ship = default;

        await server.WaitPost(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            var other = maps.CreateGridEntity(map.MapId);
            ship = other.Owner;
            entMan.System<SharedTransformSystem>().SetCoordinates(ship, new EntityCoordinates(map.MapUid, new Vector2(0f, 30f)));
            for (var x = 0; x < 8; x++)
            {
                maps.SetTile(station, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
                maps.SetTile(ship, other.Comp, new Vector2i(x, 0), map.Tile.Tile);
            }

            entMan.EnsureComponent<WGTradeStationComponent>(station).Id = "SomewhereNew";
            entMan.EnsureComponent<CompanyComponent>(station).CompanyName = "TSF";
            entMan.EnsureComponent<ShuttleDeedComponent>(ship);
        });

        // The station is marked before either AI comes aboard, so neither counts as mapped there.
        await pair.RunTicksSync(pair.SecondsToTicks(2f));

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGAiStationLockComponent>(station), Is.True, "The station isn't marked.");
            Assert.That(entMan.HasComponent<WGAiStationLockComponent>(ship), Is.False, "A player's ship is marked.");
            Assert.That(players, Has.None.Matches<ICommonSession>(player => admins.IsAdmin(player)), "A test player is an admin.");

            var interaction = entMan.System<SharedInteractionSystem>();
            var ui = entMan.System<SharedUserInterfaceSystem>();
            var foreign = SpawnAi(entMan, new EntityCoordinates(station, new Vector2(0.5f, 0.5f)));
            var aligned = SpawnAi(entMan, new EntityCoordinates(station, new Vector2(1.5f, 0.5f)), "PlayerStationAiTSFMC");
            var aboard = SpawnAi(entMan, new EntityCoordinates(ship, new Vector2(0.5f, 0.5f)));
            var stationApc = entMan.SpawnAttachedTo("APCBasic", new EntityCoordinates(station, new Vector2(3.5f, 0.5f)));
            var shipApc = entMan.SpawnAttachedTo("APCBasic", new EntityCoordinates(ship, new Vector2(3.5f, 0.5f)));
            server.PlayerMan.SetAttachedEntity(players[0], foreign);
            server.PlayerMan.SetAttachedEntity(players[1], aligned);
            server.PlayerMan.SetAttachedEntity(players[2], aboard);

            bool Open(EntityUid ai, EntityUid apc)
            {
                interaction.InteractionActivate(ai, apc);
                return ui.IsUiOpen(apc, ApcUiKey.Key, ai);
            }

            // What the server asks before it passes on a press of the APC's breaker.
            bool Toggle(EntityUid ai, EntityUid apc)
            {
                var press = new BoundUserInterfaceMessageAttempt(ai, apc, ApcUiKey.Key, new ApcToggleMainBreakerMessage());
                entMan.EventBus.RaiseEvent(EventSource.Local, ref press);
                return !press.Cancelled;
            }

            Assert.Multiple(() =>
            {
                Assert.That(Open(foreign, stationApc), Is.False, "A foreign AI opened a station's APC.");
                Assert.That(Toggle(foreign, stationApc), Is.False, "A foreign AI could switch a station's APC.");
                Assert.That(Open(aligned, stationApc), Is.True, "A station's own AI can't open its APC.");
                Assert.That(Toggle(aligned, stationApc), Is.True, "A station's own AI can't switch its APC.");
                Assert.That(Open(aboard, shipApc), Is.True, "A foreign AI can't open the APC of its own ship.");
                Assert.That(Toggle(aboard, shipApc), Is.True, "A foreign AI can't switch the APC of its own ship.");
            });

            foreach (var player in players)
            {
                server.PlayerMan.SetAttachedEntity(player, null);
            }

            server.CfgMan.SetCVar(CCVars.ConsoleLoginLocal, CCVars.ConsoleLoginLocal.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A depot has no faction, so a visiting AI may sell there. A faction station's counters stay its own.</summary>
    [Test]
    public async Task AStationWithNoFactionServesAVisitingAiTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var admins = server.ResolveDependency<IAdminManager>();
        // Local logins are admins otherwise, and a station refuses no admin.
        await server.WaitPost(() => server.CfgMan.SetCVar(CCVars.ConsoleLoginLocal, false));
        var players = await server.AddDummySessions(2);
        var depot = map.Grid.Owner;
        EntityUid owned = default;

        await server.WaitPost(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            var other = maps.CreateGridEntity(map.MapId);
            owned = other.Owner;
            entMan.System<SharedTransformSystem>().SetCoordinates(owned, new EntityCoordinates(map.MapUid, new Vector2(0f, 30f)));
            for (var x = 0; x < 8; x++)
            {
                maps.SetTile(depot, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
                maps.SetTile(owned, other.Comp, new Vector2i(x, 0), map.Tile.Tile);
            }

            entMan.EnsureComponent<WGTradeStationComponent>(depot).Id = "SomewhereNew";
            entMan.EnsureComponent<WGTradeStationComponent>(owned).Id = "SomewhereElse";
            entMan.EnsureComponent<CompanyComponent>(owned).CompanyName = "TSF";
        });

        await pair.RunTicksSync(pair.SecondsToTicks(2f));

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGAiStationLockComponent>(depot).Factions, Is.Empty, "The depot has a faction.");
            Assert.That(entMan.GetComponent<WGAiStationLockComponent>(owned).Factions, Is.Not.Empty, "The station has no faction.");
            Assert.That(players, Has.None.Matches<ICommonSession>(player => admins.IsAdmin(player)), "A test player is an admin.");

            var interaction = entMan.System<SharedInteractionSystem>();
            var ui = entMan.System<SharedUserInterfaceSystem>();
            EntityUid At(EntityUid grid, string proto, float x) =>
                entMan.SpawnAttachedTo(proto, new EntityCoordinates(grid, new Vector2(x, 0.5f)));

            var visitor = SpawnAi(entMan, new EntityCoordinates(depot, new Vector2(0.5f, 0.5f)));
            var intruder = SpawnAi(entMan, new EntityCoordinates(owned, new Vector2(0.5f, 0.5f)));
            server.PlayerMan.SetAttachedEntity(players[0], visitor);
            server.PlayerMan.SetAttachedEntity(players[1], intruder);

            var depotPallet = At(depot, "ComputerPalletConsole", 3.5f);
            var depotApc = At(depot, "APCBasic", 4.5f);
            var ownedPallet = At(owned, "ComputerPalletConsole", 3.5f);
            var depotVendor = At(depot, "VendingMachineTraderDepot", 5.5f);
            var ownedVendor = At(owned, "VendingMachineTraderDepot", 5.5f);
            // The grids have no power, and power isn't what is tested.
            entMan.RemoveComponent<ActivatableUIRequiresPowerComponent>(depotPallet);
            entMan.RemoveComponent<ActivatableUIRequiresPowerComponent>(ownedPallet);

            // A cyborg is an AI's while it names that AI.
            var visiting = At(depot, "BorgChassisEngineer", 1.5f);
            var intruding = At(owned, "BorgChassisEngineer", 1.5f);
            entMan.EnsureComponent<AiRemoteControllerComponent>(visiting).AiHolder = visitor;
            entMan.EnsureComponent<AiRemoteControllerComponent>(intruding).AiHolder = intruder;

            bool Open(EntityUid ai, EntityUid console)
            {
                interaction.InteractionActivate(ai, console);
                return ui.IsUiOpen(console, CargoPalletConsoleUiKey.Sale, ai);
            }

            bool Press(EntityUid actor, EntityUid target, Enum key, BoundUserInterfaceMessage message)
            {
                var press = new BoundUserInterfaceMessageAttempt(actor, target, key, message);
                entMan.EventBus.RaiseEvent(EventSource.Local, ref press);
                return !press.Cancelled;
            }

            bool Sell(EntityUid actor, EntityUid console) =>
                Press(actor, console, CargoPalletConsoleUiKey.Sale, new CargoPalletSellMessage());

            bool Toggle(EntityUid actor, EntityUid apc) =>
                Press(actor, apc, ApcUiKey.Key, new ApcToggleMainBreakerMessage());

            bool Touch(EntityUid cyborg, EntityUid target)
            {
                var attempt = new InteractionAttemptEvent(cyborg, target);
                entMan.EventBus.RaiseLocalEvent(cyborg, ref attempt);
                return !attempt.Cancelled;
            }

            Assert.Multiple(() =>
            {
                Assert.That(Open(visitor, depotPallet), Is.True, "A visiting AI can't open a depot's pallet console.");
                Assert.That(Sell(visitor, depotPallet), Is.True, "A visiting AI can't sell at a depot.");
                Assert.That(Touch(visiting, depotPallet), Is.True, "A visiting AI's cyborg can't use a depot's pallet console.");
                Assert.That(Sell(visiting, depotPallet), Is.True, "A visiting AI's cyborg can't sell at a depot.");
                Assert.That(Touch(visiting, depotVendor), Is.True, "A visiting AI's cyborg can't use a depot's trade vendor.");
                Assert.That(Touch(intruding, ownedVendor), Is.False, "A foreign AI's cyborg used a faction station's trade vendor.");
                Assert.That(Toggle(visitor, depotApc), Is.False, "A visiting AI could switch a depot's APC.");
                Assert.That(Touch(visiting, depotApc), Is.False, "A visiting AI's cyborg could work a depot's APC.");
                Assert.That(Toggle(visiting, depotApc), Is.False, "A visiting AI's cyborg could switch a depot's APC.");
                Assert.That(Press(visitor, depotPallet, WiresUiKey.Key, new WiresActionMessage(0, WiresAction.Cut)), Is.False,
                    "A visiting AI could cut a depot console's wires.");
                Assert.That(Open(intruder, ownedPallet), Is.False, "A foreign AI opened a faction station's pallet console.");
                Assert.That(Sell(intruder, ownedPallet), Is.False, "A foreign AI could sell at a faction station.");
                Assert.That(Touch(intruding, ownedPallet), Is.False, "A foreign AI's cyborg used a faction station's pallet console.");
                Assert.That(Sell(intruding, ownedPallet), Is.False, "A foreign AI's cyborg could sell at a faction station.");
            });

            entMan.GetComponent<AiRemoteControllerComponent>(visiting).AiHolder = null;
            entMan.GetComponent<AiRemoteControllerComponent>(intruding).AiHolder = null;
            foreach (var player in players)
            {
                server.PlayerMan.SetAttachedEntity(player, null);
            }

            server.CfgMan.SetCVar(CCVars.ConsoleLoginLocal, CCVars.ConsoleLoginLocal.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A visiting AI's cyborg mends a damaged machine with its applicator, and works it no other way.</summary>
    [Test]
    public async Task AForeignAisCyborgMendsButDoesNotRunAStationsMachinesTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var admins = server.ResolveDependency<IAdminManager>();
        // Local logins are admins otherwise, and a station refuses no admin.
        await server.WaitPost(() => server.CfgMan.SetCVar(CCVars.ConsoleLoginLocal, false));
        var players = await server.AddDummySessions(1);
        var station = map.Grid.Owner;
        var shell = EntityUid.Invalid;
        var smes = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < 8; x++)
            {
                maps.SetTile(station, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            }

            entMan.EnsureComponent<WGTradeStationComponent>(station).Id = "SomewhereNew";
            entMan.EnsureComponent<CompanyComponent>(station).CompanyName = "TSF";
        });

        // The station is marked before the AI comes aboard, so it doesn't count as mapped there.
        for (var tick = 0; tick < pair.SecondsToTicks(10f) && !entMan.HasComponent<WGAiStationLockComponent>(station); tick++)
        {
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGAiStationLockComponent>(station), Is.True, "The station was never marked.");
            Assert.That(players, Has.None.Matches<ICommonSession>(player => admins.IsAdmin(player)), "A test player is an admin.");

            var blocker = entMan.System<ActionBlockerSystem>();
            var borgs = entMan.System<BorgSystem>();
            var containers = entMan.System<SharedContainerSystem>();
            var damageables = entMan.System<DamageableSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var interaction = entMan.System<SharedInteractionSystem>();
            var ui = entMan.System<SharedUserInterfaceSystem>();
            var verbs = entMan.System<SharedVerbSystem>();
            var blunt = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 10);
            EntityCoordinates At(float x) => new(station, new Vector2(x, 0.5f));

            var ai = SpawnAi(entMan, At(0.5f));
            server.PlayerMan.SetAttachedEntity(players[0], ai);
            var vendor = entMan.SpawnAttachedTo("VendingMachineCola", At(1.5f));
            shell = entMan.SpawnAttachedTo("BorgChassisEngineer", At(2.5f));
            smes = entMan.SpawnAttachedTo("SMESBasic", At(3.5f));
            // The grid has no power, and power isn't what is tested.
            entMan.RemoveComponent<ActivatableUIRequiresPowerComponent>(vendor);

            var cell = entMan.SpawnAttachedTo("PowerCellHigh", At(2.5f));
            Assert.That(containers.Insert(cell, containers.GetContainer(shell, "cell_slot"), force: true), "The cyborg took no cell.");
            var module = entMan.GetComponent<BorgChassisComponent>(shell).ModuleContainer.ContainedEntities
                .Single(m => entMan.GetComponent<MetaDataComponent>(m).EntityPrototype?.ID == "BorgModuleTool");
            borgs.InstallAllModules(shell);
            borgs.UnselectModule(shell);
            borgs.SelectModule(shell, module);

            void Hold(string proto)
            {
                var tool = hands.EnumerateHeld(shell)
                    .Single(held => entMan.GetComponent<MetaDataComponent>(held).EntityPrototype?.ID == proto);
                Assert.That(hands.IsHolding(shell, tool, out var hand), $"The cyborg has no {proto}.");
                Assert.That(hands.TrySetActiveHand(shell, hand!.Name), $"The cyborg can't take its {proto}.");
            }

            var open = Loc.GetString(entMan.GetComponent<ActivatableUIComponent>(vendor).VerbText);
            bool Listed() => verbs.GetLocalVerbs(vendor, shell, typeof(ActivationVerb)).Any(verb => verb.Text == open);

            // True if the activation reached the machine. The window is shut again for the next try.
            bool Activates()
            {
                var reached = interaction.InteractionActivate(shell, vendor, checkUseDelay: false);
                ui.CloseUi(vendor, VendingMachineUiKey.Key, shell);
                return reached;
            }

            // Its own to work, the machine has a verb and opens, so a refusal below is the station's.
            Hold("NaniteApplicator");
            damageables.TryChangeDamage(vendor, blunt, ignoreResistances: true);
            Assert.That(Listed(), Is.True, "The vendor has no verb to refuse.");
            Assert.That(Activates(), Is.True, "The vendor doesn't open for anyone.");

            var remote = entMan.EnsureComponent<AiRemoteControllerComponent>(shell);
            remote.AiHolder = ai;

            Assert.Multiple(() =>
            {
                Assert.That(blocker.CanInteract(shell, smes), Is.False, "A foreign AI's cyborg reached a whole SMES.");
                Assert.That(blocker.CanInteract(shell, vendor), Is.True, "A foreign AI's cyborg can't reach a machine to mend it.");
                Assert.That(Listed(), Is.False, "The applicator opened a damaged machine to its verbs.");
                Assert.That(Activates(), Is.False, "The applicator let a damaged machine be activated.");
            });

            damageables.TryChangeDamage(smes, blunt, ignoreResistances: true);
            Hold("Crowbar");
            Assert.That(blocker.CanInteract(shell, smes), Is.False, "A tool that mends nothing got a foreign AI's cyborg through.");

            Hold("NaniteApplicator");
            var applicator = hands.GetActiveItem(shell)!.Value;
            Assert.That(interaction.InteractUsing(shell, applicator, smes, At(3.5f)), Is.True, "The repair didn't start.");
        });

        float Left() => entMan.GetComponent<DamageableComponent>(smes).TotalDamage.Float();
        for (var tick = 0; tick < pair.SecondsToTicks(10f) && Left() > 0f; tick++)
        {
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(Left(), Is.Zero, "The SMES was never mended.");
            entMan.GetComponent<AiRemoteControllerComponent>(shell).AiHolder = null;
            server.PlayerMan.SetAttachedEntity(players[0], null);
            server.CfgMan.SetCVar(CCVars.ConsoleLoginLocal, CCVars.ConsoleLoginLocal.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }
}
