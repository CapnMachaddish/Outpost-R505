using System.Linq;
using Content.Server._WG.RoundSetup;
using Content.Server.Station.Components;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.RoundSetup;
using Content.Shared.Maps;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

public sealed partial class ShipScenarioTest
{
    /// <summary>
    /// Every faction's jobs carry its company, some station has a slot for the job its base goes by, and ASF, contractor
    /// and Caelestinus crews get their own ships.
    /// </summary>
    [Test]
    public async Task CivilFactionsHaveJobsBasesAndShips()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        await pair.Server.WaitAssertion(() =>
        {
            var system = pair.Server.System<WGShipScenarioSystem>();
            var prototypes = pair.Server.ProtoMan;
            var factory = pair.Server.ResolveDependency<IComponentFactory>();
            var offered = prototypes.EnumeratePrototypes<GameMapPrototype>()
                .SelectMany(map => map.Stations.Values)
                .Select(station => station.StationComponentOverrides.TryGetComponent<StationJobsComponent>(factory, out var jobs) ? jobs : null)
                .Where(jobs => jobs != null)
                .SelectMany(jobs => jobs.SetupAvailableJobs)
                .Where(entry => entry.Value.Length > 0 && entry.Value[0] != 0)
                .Select(entry => entry.Key.Id)
                .ToHashSet();

            Assert.Multiple(() =>
            {
                foreach (var faction in WGFactionCrewPolicy.All)
                {
                    Assert.That(offered, Does.Contain(WGFactionCrewPolicy.CommandJob(faction)), $"{faction} has no base.");
                    foreach (var job in WGFactionCrewPolicy.Jobs(faction))
                    {
                        Assert.That(WGFactionCrewPolicy.Rank(faction, job), Is.GreaterThanOrEqualTo(0), job);
                        Assert.That(prototypes.Index<JobPrototype>(job).AssignedCompany.Id, Is.EqualTo(WGFactionCrewPolicy.Company(faction)), job);
                    }
                }

                var asf = system.GetVessels(WGCrewFaction.ASF).Select(ship => ship.Id).ToList();
                Assert.That(asf, Is.SupersetOf(new[] { "WGAsfGleaner", "WGAsfGuardian", "WGAsfSurveyor" }));
                Assert.That(asf.All(ship => ship.StartsWith("WGAsf")), Is.True, "Only the Federation's own hulls.");
                Assert.That(asf, Does.Not.Contain("WGAsfLodestar"), "A ship earned by research was for sale.");

                Assert.That(system.IsVesselAvailable("Akasono", WGCrewFaction.MMC, "MMCEmployee"), Is.True);
                Assert.That(system.IsVesselAvailable("Kite", WGCrewFaction.MMC, "MMCEmployee"), Is.False, "A security ship opened for an employee.");
                Assert.That(system.IsVesselAvailable("Kite", WGCrewFaction.MMC, "MMCSecurity"), Is.True);
                Assert.That(system.IsVesselAvailable("Yukikaze", WGCrewFaction.MMC, "MMCSecurity"), Is.False, "A ship earned by research was for sale.");

                var contractor = Groups(WGCrewFaction.Contractors, "TsfCivilian");
                Assert.That(contractor, Does.Contain(ShipyardConsoleUiKey.Shipyard));
                Assert.That(contractor, Does.Not.Contain(ShipyardConsoleUiKey.Sr));
                Assert.That(contractor, Does.Not.Contain(ShipyardConsoleUiKey.Security));

                Assert.That(Groups(WGCrewFaction.Caelestinus, "MdMedic"), Is.SubsetOf(new[] { ShipyardConsoleUiKey.Medical, ShipyardConsoleUiKey.Sr }));
                Assert.That(system.IsVesselAvailable("Lightning", WGCrewFaction.Caelestinus, "SecurityGuard"), Is.True);
                Assert.That(system.IsVesselAvailable("WGDread", WGCrewFaction.Caelestinus, "SecurityGuard"), Is.False, "A command ship opened for a judge.");
                Assert.That(system.IsVesselAvailable("Lightning", WGCrewFaction.Caelestinus, "NFJanitor"), Is.False);
            });

            ShipyardConsoleUiKey[] Groups(WGCrewFaction faction, string job) =>
                system.GetVessels(faction, job).Select(ship => prototypes.Index<VesselPrototype>(ship.Id).Group).Distinct().ToArray();
        });
        await pair.CleanReturnAsync();
    }
}
