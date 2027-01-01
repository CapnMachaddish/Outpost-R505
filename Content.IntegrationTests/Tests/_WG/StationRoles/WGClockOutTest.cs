#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._WG.StationRoles;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Store.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.StationRoles;

/// <summary>Clocking out pays a cut of the kiosk's credits, once, and only people alive and on duty have a claim on them.</summary>
[TestFixture]
[TestOf(typeof(WGClockOutSystem))]
public sealed class WGClockOutTest
{
    [Test]
    public async Task OnlyPeopleOnDutyShareThePot()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var salaries = em.System<WGStationSalarySystem>();
            var clock = em.System<WGClockOutSystem>();
            var body = DrydockTest.CreatePayer(pair, map.MapId);
            var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
            var prefs = server.ResolveDependency<Content.Server.Preferences.Managers.IServerPreferencesManager>();
            salaries.AssignRole(body, session, "MMCLiason", prefs.GetPreferences(session.UserId).SelectedCharacterIndex);

            // A body its player left behind, as after a disconnect or a respawn.
            var mate = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var kiosk = em.SpawnAttachedTo("VendingMachineMMCUplink", new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 0.5f)));
            var pot = (kiosk, em.GetComponent<WGClockOutComponent>(kiosk));
            var store = em.GetComponent<StoreComponent>(kiosk);
            store.Balance["MMCIndustrialCredit"] = FixedPoint2.New(100);

#pragma warning disable RA0002
            em.GetComponent<WGStationRoleComponent>(body).DutySeconds = 1800;
            var other = em.AddComponent<WGStationRoleComponent>(mate);
            other.Job = "MMCEmployee";
            other.User = session.UserId;
            other.DutySeconds = 5400;
#pragma warning restore RA0002

            Assert.That(clock.Cut(pot, body), Is.EqualTo(100), "A body left behind took a share.");
            Assert.That(clock.TryClockOut(pot, mate), Is.False, "Only a player on duty can clock out.");

            em.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
            Assert.That(clock.Cut(pot, body), Is.Zero, "The dead have no claim.");
            Assert.That(clock.TryClockOut(pot, body), Is.False);
            em.System<MobStateSystem>().ChangeMobState(body, MobState.Alive);

            Assert.That(clock.TryClockOut(pot, body), Is.True);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(store.Balance["MMCIndustrialCredit"], Is.EqualTo(FixedPoint2.Zero));
                Assert.That(em.HasComponent<WGStationRoleComponent>(body), Is.False, "They left the payroll.");
                Assert.That(clock.TryClockOut(pot, body), Is.False, "Nobody clocks out twice.");
            }
        });

        await pair.CleanReturnAsync();
    }
}
