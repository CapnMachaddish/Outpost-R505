#nullable enable
using System.Numerics;
using Content.Server._WG.AiStations;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.Administration.Managers;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.AiStations;
using Content.Shared.APC;
using Content.Shared.CCVar;
using Content.Shared.Interaction;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using static Content.IntegrationTests.Tests._WG.Cyborgs.WGAiTestHelpers;

namespace Content.IntegrationTests.Tests._WG.AiStations;

/// <summary>An AI works nothing on another faction's station.</summary>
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
}
