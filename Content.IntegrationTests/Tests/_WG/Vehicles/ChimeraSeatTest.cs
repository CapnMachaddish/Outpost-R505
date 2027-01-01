#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Popups;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared._WG.Vehicles.Weapons;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Vehicles;

/// <summary>A chimera can't take a vehicle's driver or gunner seats, is told why, and can still ride as a passenger.</summary>
[TestFixture]
public sealed class ChimeraSeatTest
{
    private const string Chimera = "MobLetoferolHorror";

    [Test]
    public async Task ChimeraIsRefusedEveryCrewSeat()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGVehicleSeatCVars.RefuseChimeras, true);
            var factory = entMan.ComponentFactory;
            var seats = new List<string>();
            foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (!proto.Abstract &&
                    (proto.TryComp<VehicleDriverSeatComponent>(out _, factory) ||
                     proto.TryComp<VehicleWeaponsSeatComponent>(out _, factory) ||
                     proto.TryComp<VehiclePortGunSeatComponent>(out _, factory)))
                {
                    seats.Add(proto.ID);
                }
            }

            Assert.That(seats, Does.Contain("RMCSeatTankDriver"));
            Assert.That(seats, Does.Contain("RMCSeatTankGunner"));
            Assert.That(seats, Does.Contain("RMCSeatArmoredPortGunOperator"));

            var buckle = server.System<SharedBuckleSystem>();
            var chimera = entMan.SpawnAttachedTo(Chimera, map.GridCoords);
            var human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            using (Assert.EnterMultipleScope())
            {
                foreach (var id in seats)
                {
                    var seat = entMan.SpawnAttachedTo(id, map.GridCoords);
                    Assert.That(buckle.TryBuckle(chimera, chimera, seat), Is.False, $"{id}: a chimera took the seat.");
                    Assert.That(buckle.TryBuckle(chimera, human, seat), Is.False, $"{id}: a human strapped a chimera in.");
                    buckle.TryUnbuckle(chimera, chimera);
                    Assert.That(buckle.TryBuckle(human, human, seat), Is.True, $"{id}: a human was refused the seat.");
                    buckle.TryUnbuckle(human, human);
                    entMan.DeleteEntity(seat);
                }

                var passenger = entMan.SpawnAttachedTo("CMSeatPassenger", map.GridCoords);
                Assert.That(buckle.TryBuckle(chimera, chimera, passenger), Is.True, "A chimera was refused a passenger seat.");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RefusedChimeraIsTold()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();

        EntityUid chimera = default, seat = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGVehicleSeatCVars.RefuseChimeras, true);
            chimera = server.EntMan.SpawnAttachedTo(Chimera, map.GridCoords);
            seat = server.EntMan.SpawnAttachedTo("RMCSeatTankGunner", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, chimera);
        });
        await pair.RunTicksSync(20);

        await client.WaitAssertion(() =>
        {
            var user = client.EntMan.GetEntity(server.EntMan.GetNetEntity(chimera));
            var target = client.EntMan.GetEntity(server.EntMan.GetNetEntity(seat));

            Assert.That(client.System<SharedBuckleSystem>().TryBuckle(user, user, target), Is.False, "The client let the chimera sit.");
            Assert.That(client.EntMan.GetComponent<BuckleComponent>(user).Buckled, Is.False);

            var labels = client.System<PopupSystem>().WorldLabels.Select(label => label.Text).ToList();
            Assert.That(labels, Does.Contain(client.Resolve<ILocalizationManager>().GetString("wg-vehicle-seat-chimera")));
            Assert.That(labels, Does.Not.Contain("wg-vehicle-seat-chimera"), "The message has no text.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With the server setting off a chimera takes any crew seat, and its client expects that.</summary>
    [Test]
    public async Task ChimeraSitsWhenTheSettingIsOff()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();

        Assert.That(WGVehicleSeatCVars.RefuseChimeras.DefaultValue, Is.True, "Chimeras are allowed by default.");

        EntityUid chimera = default, seat = default;
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGVehicleSeatCVars.RefuseChimeras, false);
            var buckle = server.System<SharedBuckleSystem>();
            chimera = server.EntMan.SpawnAttachedTo(Chimera, map.GridCoords);
            using (Assert.EnterMultipleScope())
            {
                foreach (var id in new[] { "RMCSeatTankDriver", "RMCSeatTankGunner", "RMCSeatArmoredPortGunOperator" })
                {
                    var crewSeat = server.EntMan.SpawnAttachedTo(id, map.GridCoords);
                    Assert.That(buckle.TryBuckle(chimera, chimera, crewSeat), Is.True, $"{id}: a chimera was refused.");
                    buckle.TryUnbuckle(chimera, chimera);
                    server.EntMan.DeleteEntity(crewSeat);
                }
            }

            seat = server.EntMan.SpawnAttachedTo("RMCSeatTankGunner", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, chimera);
        });
        await pair.RunTicksSync(20);

        await client.WaitAssertion(() =>
        {
            var user = client.EntMan.GetEntity(server.EntMan.GetNetEntity(chimera));
            var target = client.EntMan.GetEntity(server.EntMan.GetNetEntity(seat));
            Assert.That(client.System<SharedBuckleSystem>().TryBuckle(user, user, target), Is.True, "The client still refused the chimera.");
        });

        await pair.CleanReturnAsync();
    }
}
