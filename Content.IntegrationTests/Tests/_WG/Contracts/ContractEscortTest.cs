#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Shared.Mind;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>A favour escort fires only on ships crewed by its listed hostile factions with no players aboard.</summary>
[TestFixture]
public sealed class ContractEscortTest
{
    [Test]
    public async Task EscortsFireOnlyOnTheirFoes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var alert = entMan.System<WGCrewAlertSystem>();
        var factions = entMan.System<NpcFactionSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var mapSystem = entMan.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            EntityUid Ship(float x)
            {
                var grid = mapSystem.CreateGridEntity(map.MapId);
                entMan.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, new Vector2(x, 0f));
                mapSystem.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, map.Tile.Tile);
                mapSystem.SetTile(grid.Owner, grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
                return grid.Owner;
            }

            EntityUid Crew(EntityUid ship, string faction)
            {
                var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ship, 0.5f, 0.5f));
                factions.ClearFactions(mob, false);
                factions.AddFaction(mob, faction);
                return mob;
            }

            var escort = Ship(0f);
            var raider = Ship(100f);
            var trader = Ship(200f);
            var boarded = Ship(300f);
            Crew(raider, "WGAds");
            Crew(trader, "NanoTrasen");
            Crew(boarded, "WGAshfallReavers");
            var player = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(boarded, 1.5f, 0.5f));
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Boarded Player").Owner, player);

            Assert.That(alert.IsFoe(escort, raider), Is.True, "Any ship counts as a foe for a wing with no foes listed.");
            entMan.EnsureComponent<WGCrewFoesComponent>(escort).Factions = new HashSet<string> { "WGAds", "WGAshfallReavers" };
            Assert.Multiple(() =>
            {
                Assert.That(alert.IsFoe(escort, raider), Is.True, "The escort would not fire on an ADS ship.");
                Assert.That(alert.IsFoe(escort, trader), Is.False, "The escort would fire on a neutral ship.");
                Assert.That(alert.IsFoe(escort, boarded), Is.False, "The escort would fire on a ship with a player aboard.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
