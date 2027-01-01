using System.Linq;
using Content.Server.Station.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._NF.StationRecords;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Roles;
using Content.Shared.StationRecords;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Asf;

/// <summary>Checks which ASF roles open which Lantern Post doors and lockers, who changes its job slots, and that every ASF role can use the shipyard console.</summary>
[TestFixture]
public sealed class AsfAccessTest
{
    private static readonly string[] Jobs = ["WGAsfEnvoy", "WGAsfEnforcer", "WGAsfFieldResearcher", "WGAsfColonist"];

    /// <summary>Lock, then the jobs whose ID opens it.</summary>
    private static readonly (string Target, string[] Allowed)[] Locks =
    [
        ("WGAsfAirlock", Jobs),
        ("WGAsfAirlockBridge", ["WGAsfEnvoy", "WGAsfEnforcer", "WGAsfFieldResearcher"]),
        ("WGAsfAirlockSecurity", ["WGAsfEnvoy", "WGAsfEnforcer"]),
        ("WGAsfLockerSecurity", ["WGAsfEnvoy", "WGAsfEnforcer"]),
        ("WGAsfAirlockCommand", ["WGAsfEnvoy"]),
    ];

    private static readonly EntProtoId ShipyardConsole = "WGAsfComputerShipyard";
    private static readonly EntProtoId RecordsConsole = "ComputerStationRecords";
    // A plain string: the YAML linter does not know game maps as a prototype kind.
    private const string LanternPost = "WGAsfLantern";

    [Test]
    public async Task AsfRolesOpenTheirLocks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();
        var access = entities.System<AccessReaderSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            foreach (var job in Jobs)
            {
                var card = entities.SpawnAttachedTo(job + "IDCard", map.GridCoords);
                foreach (var (target, allowed) in Locks)
                {
                    var lockEnt = entities.SpawnAttachedTo(target, map.GridCoords);
                    Assert.That(access.IsAllowed(card, lockEnt), Is.EqualTo(allowed.Contains(job)),
                        allowed.Contains(job) ? $"{job} should open {target}." : $"{job} shouldn't open {target}.");
                    entities.DeleteEntity(lockEnt);
                }

                Assert.That(prototypes.Index<JobPrototype>(job).AssignedCompany.Id, Is.EqualTo("WGAsf"));
            }

            // A buyer's only ID card is in the console's slot while they buy, so the console must not check ID access.
            var console = prototypes.Index(ShipyardConsole);
            Assert.That(console.TryComp<AccessReaderComponent>(out _, factory), Is.False,
                $"{ShipyardConsole} checks ID access, which denies a buyer whose card is in its slot.");
            Assert.That(console.TryComp<CompanyAccessReaderComponent>(out var company, factory), Is.True);
            Assert.That(company!.RequiredCompanies.Select(c => c.Id), Does.Contain("WGAsf"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Only the Envoy's ID changes Lantern Post's job slots at the station records console.</summary>
    [Test]
    public async Task OnlyTheEnvoyChangesJobSlots()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var jobs = entities.System<StationJobsSystem>();
        var hands = entities.System<SharedHandsSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var config = prototypes.Index<GameMapPrototype>(LanternPost).Stations[LanternPost];
            var station = entities.System<StationSystem>().InitializeNewStation(config, [map.Grid.Owner]);
            var console = entities.SpawnAttachedTo(RecordsConsole, map.GridCoords);

            int? Slots()
            {
                Assert.That(jobs.TryGetJobSlot(station, "WGAsfEnvoy", out var slots), Is.True, "Lantern Post has no Envoy job.");
                return slots;
            }

            void Adjust(EntityUid actor, int amount)
            {
                entities.EventBus.RaiseLocalEvent(console, new AdjustStationJobMsg("WGAsfEnvoy", amount) { Actor = actor, UiKey = GeneralStationRecordConsoleKey.Key });
            }

            try
            {
                Assert.That(Slots(), Is.EqualTo(1), "Lantern Post should start with one Envoy slot.");

                var visitor = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
                Adjust(visitor, 1);
                Assert.That(Slots(), Is.EqualTo(1), "Someone with no ID opened an Envoy slot.");

                foreach (var job in Jobs)
                {
                    var user = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
                    var card = entities.SpawnAttachedTo(job + "IDCard", map.GridCoords);
                    Assert.That(hands.TryPickupAnyHand(user, card), Is.True, $"{job} couldn't hold their ID card.");

                    var isEnvoy = job == "WGAsfEnvoy";
                    Adjust(user, 1);
                    Assert.That(Slots(), Is.EqualTo(isEnvoy ? 2 : 1), isEnvoy ? $"{job} should open a slot." : $"{job} shouldn't open a slot.");
                    Adjust(user, -1);
                    Assert.That(Slots(), Is.EqualTo(1), isEnvoy ? $"{job} should close a slot." : $"{job} shouldn't close a slot.");
                }
            }
            finally
            {
                entities.DeleteEntity(station);
            }
        });

        await pair.CleanReturnAsync();
    }
}
