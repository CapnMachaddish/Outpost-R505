#nullable enable
using Content.Server._Crescent.ShipShields;
using Content.Server._Mono.AlertLevel;
using Content.Server._NF.SectorServices;
using Content.Server._WG.ColdWar;
using Content.Server.Power.Components;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._WG.ShipShields;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.ColdWar;

/// <summary>A faction base's shield outlasts any fire while the war level is COLD, falls while it is HOT, and admins can say otherwise.</summary>
[TestFixture]
[TestOf(typeof(WGPeaceShieldSystem))]
public sealed class PeaceShieldTest
{
    [Test]
    public async Task BaseShieldsHoldUntilTheWar()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var shields = entMan.System<ShipShieldsSystem>();
            var peace = entMan.System<WGPeaceShieldSystem>();
            var warLevel = entMan.System<WarLevelSystem>();

            // The war level lives on the sector service entity, which a station's host component brings up.
            var host = entMan.Spawn(null, MapCoordinates.Nullspace);
            entMan.AddComponent<StationSectorServiceHostComponent>(host);
            warLevel.SetLevel(false);

            var generator = entMan.SpawnAttachedTo("ShieldGeneratorPOI", map.GridCoords);
            var emitter = entMan.GetComponent<ShipShieldEmitterComponent>(generator);
            entMan.GetComponent<ApcPowerReceiverComponent>(generator).Powered = true;
            entMan.AddComponent<WGPeaceShieldComponent>(map.Grid.Owner);
            shields.Update(1.5f);
            Assert.That(emitter.Shield, Is.Not.Null, "The shield never came up.");

            bool Survives()
            {
                emitter.Damage = emitter.DamageLimit * 2f;
                shields.Update(1.5f);
                return emitter.Shield != null;
            }

            Assert.That(Survives(), Is.True, "The shield fell while the war level was COLD.");
            Assert.That(entMan.GetComponent<WGShipShieldVisualsComponent>(emitter.Shield!.Value).Health, Is.GreaterThan(0.1f), "The held shield shows as spent.");

            peace.Mode = WGPeaceShieldMode.Hold;
            warLevel.SetLevel(true);
            Assert.That(Survives(), Is.True, "The admins' hold didn't outlast the war level.");

            peace.Mode = WGPeaceShieldMode.Auto;
            Assert.That(Survives(), Is.False, "The shield can't be shot down in a war.");

            warLevel.SetLevel(false);
            peace.Mode = WGPeaceShieldMode.Auto;
            entMan.DeleteEntity(host);
        });
        await pair.CleanReturnAsync();
    }
}
