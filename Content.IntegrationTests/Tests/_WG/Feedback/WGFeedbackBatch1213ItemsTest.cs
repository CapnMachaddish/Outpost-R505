#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Server._Corvax.Respawn;
using Content.Server._NF.BountyContracts;
using Content.Server._NF.SectorServices;
using Content.Server._WG.Photography;
using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Server.GameTicking;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Server.StationRecords;
using Content.Server.StationRecords.Systems;
using Content.Server.Verbs;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._NF.BountyContracts;
using Content.Shared.Access.Systems;
using Content.Shared.Chemistry;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DoAfter;
using Content.Shared.Exchanger;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Movement.Events;
using Content.Shared.Preferences;
using Content.Shared.Projectiles;
using Content.Shared.Roles;
using Content.Shared.Stacks;
using Content.Shared.StationRecords;
using Content.Shared.Storage;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Item and interface bugs from the feedback batch of 2026-12-13, with exceptions found in the live logs.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1213ItemsTest
{
    private const string Garbage = "WGTestDriftingGarbage";
    private const string Wall = "WGTestStaticWall";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Garbage}
  components:
  - type: SpaceGarbage
  - type: Physics
    bodyType: Dynamic
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeCircle
          radius: 0.2

- type: entity
  id: {Wall}
  components:
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeCircle
          radius: 0.2
";

    /// <summary>Report 2185: a loaded album stayed outside every map when bag and hands had no room.</summary>
    [Test]
    public async Task AlbumLandsAtTheFeetOfAFullCharacter()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var hands = server.System<SharedHandsSystem>();
            var xform = server.System<SharedTransformSystem>();
            var human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            while (hands.TryGetEmptyHand(human, out _))
                Assert.That(hands.TryPickupAnyHand(human, entMan.SpawnAttachedTo("Crowbar", map.GridCoords), checkActionBlocker: false), Is.True);

            var album = entMan.Spawn("WGPhotoAlbumPersonal", MapCoordinates.Nullspace);
            var give = typeof(PhotoAlbumSystem).GetMethod("Give", BindingFlags.Instance | BindingFlags.NonPublic)!;
            give.Invoke(server.System<PhotoAlbumSystem>(), new object[] { human, album });

            Assert.That(entMan.GetComponent<TransformComponent>(album).MapID, Is.EqualTo(map.MapId), "The album was left outside the map.");
            Assert.That((xform.GetWorldPosition(album) - xform.GetWorldPosition(human)).Length(), Is.LessThan(1f));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2183: the round restart wiped the minds of living players, which could start their respawn timers.</summary>
    [Test]
    public async Task RoundRestartStartsNoRespawnTimer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, DummyTicker = false });
        var server = pair.Server;
        var admins = server.ResolveDependency<Content.Server.Administration.Managers.IAdminManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var user = pair.Player!.UserId;

        await server.WaitPost(() =>
        {
            // Admins have no respawn timer.
            admins.DeAdmin(pair.Player!);
            server.System<GameTicker>().RestartRound();
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var until = server.System<RespawnSystem>().GetRespawnTime(user) ?? TimeSpan.Zero;
            Assert.That(until, Is.LessThanOrEqualTo(timing.CurTime));
            admins.ReAdmin(pair.Player!);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2153: bread kept a projectile's lack of friction when it wasn't in flight, and slid across the room.</summary>
    [Test]
    public async Task BreadHasFrictionUnlessInFlight()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var hands = server.System<SharedHandsSystem>();
            var human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var gun = entMan.SpawnAttachedTo("Crowbar", map.GridCoords);
            var slice = entMan.SpawnAttachedTo("FoodBreadPlainSlice", map.GridCoords);
            var projectile = entMan.GetComponent<ProjectileComponent>(slice);

            float Friction()
            {
                var ev = new TileFrictionEvent(1f);
                entMan.EventBus.RaiseLocalEvent(slice, ref ev);
                return ev.Modifier;
            }

            Assert.That(Friction(), Is.EqualTo(1f), "A slice that was never shot slides.");

            server.System<GunSystem>().ShootProjectile(slice, Vector2.UnitX, Vector2.Zero, gun);
            Assert.That(Friction(), Is.EqualTo(projectile.LinearDampening), "A slice in flight is a projectile.");

            projectile.ProjectileSpent = true;
            Assert.That(Friction(), Is.EqualTo(1f), "A slice that has hit something slides.");
            projectile.ProjectileSpent = false;

            // Fired, picked up, thrown and landed: the gun is still on record.
            Assert.That(hands.TryPickupAnyHand(human, slice, checkActionBlocker: false), Is.True);
            Assert.That(hands.TryDrop(human, slice, checkActionBlocker: false), Is.True);
            server.System<ThrowingSystem>().TryThrow(slice, Vector2.UnitX, user: human);
            server.System<ThrownItemSystem>().StopThrow(slice, entMan.GetComponent<ThrownItemComponent>(slice));
            Assert.That(projectile.Weapon, Is.EqualTo(gun));
            Assert.That(Friction(), Is.EqualTo(1f), "A slice that was shot once slides after it is thrown.");
            entMan.DeleteEntity(slice);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2152: crew who spawned at a station without records had IDs no ship door could be keyed to.</summary>
    [Test]
    public async Task EveryCrewedStationKeepsRecords()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var without = new List<string>();
            var crewed = 0;
            foreach (var gameMap in server.ProtoMan.EnumeratePrototypes<GameMapPrototype>())
            {
                if (pair.IsTestPrototype<GameMapPrototype>(gameMap.ID))
                    continue;

                foreach (var (name, config) in gameMap.Stations)
                {
                    if (!config.StationComponentOverrides.TryGetComponent<StationJobsComponent>(factory, out var jobs)
                        || jobs.SetupAvailableJobs.Count == 0)
                        continue;

                    crewed++;
                    if (!server.ProtoMan.Index(config.StationPrototype).TryComp<StationRecordsComponent>(out _, factory)
                        && !config.StationComponentOverrides.TryGetComponent<StationRecordsComponent>(factory, out _))
                        without.Add($"{gameMap.ID}/{name} ({config.StationPrototype})");
                }
            }

            Assert.That(crewed, Is.GreaterThan(0));
            Assert.That(without, Is.Empty, "These stations spawn crew but keep no crew records.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>ASF crew get an ID keyed to a record at their own station, and stay off the sector's records and the list of bounty targets.</summary>
    [Test]
    public async Task AsfCrewHaveRecordsButAreUnlisted()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var records = server.System<StationRecordsSystem>();
            entMan.EnsureComponent<StationSectorServiceHostComponent>(entMan.SpawnAttachedTo(null, map.GridCoords));
            var sector = server.System<SectorServiceSystem>().GetServiceEntity();
            Assert.That(entMan.HasComponent<StationRecordsComponent>(sector), Is.True, "The sector keeps no records to test.");

            var station = entMan.Spawn("MarketFrontierOutpost", MapCoordinates.Nullspace);
            var ship = entMan.Spawn(null, MapCoordinates.Nullspace);
            entMan.EnsureComponent<StationRecordsComponent>(ship);

            var create = typeof(StationRecordsSystem).GetMethod("CreateGeneralRecord", BindingFlags.Instance | BindingFlags.NonPublic,
                new[] { typeof(EntityUid), typeof(EntityUid), typeof(HumanoidCharacterProfile), typeof(string), typeof(StationRecordsComponent) })!;
            var state = typeof(BountyContractSystem).GetMethod("GetCreateState", BindingFlags.Instance | BindingFlags.NonPublic)!;

            // Spawns a character and files it at the station, as joining there does. Returns the record its ID is keyed to.
            StationRecordKey Join(string job, string name)
            {
                var profile = HumanoidCharacterProfile.DefaultWithSpecies().WithName(name);
                var mob = server.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, new ProtoId<JobPrototype>(job), profile, null);
                create.Invoke(records, new object[] { station, mob, profile, job, entMan.GetComponent<StationRecordsComponent>(station) });
                Assert.That(server.System<SharedIdCardSystem>().TryFindIdCard(mob, out var card), Is.True, $"{job} has no ID.");
                var key = entMan.GetComponent<StationRecordKeyStorageComponent>(card).Key;
                Assert.That(key, Is.Not.Null, $"{job}'s ID has no record.");
                return key!.Value;
            }

            List<string> SectorNames() => records.GetRecordsOfType<GeneralStationRecord>(sector).Select(entry => entry.Item2.Name).ToList();

            List<string> Targets()
            {
                var args = state.GetParameters().Select(parameter => Activator.CreateInstance(parameter.ParameterType)).ToArray();
                return ((BountyContractCreateUiState) state.Invoke(server.System<BountyContractSystem>(), args)!).Targets.Select(target => target.Name).ToList();
            }

            var asf = server.ProtoMan.EnumeratePrototypes<JobPrototype>().Where(job => job.AssignedCompany == "WGAsf").ToList();
            Assert.That(asf, Is.Not.Empty);
            foreach (var job in asf)
            {
                var name = $"Unlisted {job.ID}";
                var key = Join(job.ID, name);
                Assert.That(key.OriginStation, Is.EqualTo(station), $"{job.ID}'s ID is keyed to another station's record.");
                Assert.That(records.TryGetRecord<GeneralStationRecord>(key, out var record), Is.True, $"{job.ID}'s ID is keyed to no record.");
                Assert.That(record!.Name, Is.EqualTo(name));

                // Buying a ship copies the buyer's record to it.
                records.AddRecordEntry(ship, record);
                Assert.That(SectorNames(), Does.Not.Contain(name), $"{job.ID} is in the sector records.");
                Assert.That(Targets(), Does.Not.Contain(name), $"{job.ID} can be picked as a bounty target.");
            }

            Join("TsfCivilian", "Listed Civilian");
            Assert.That(SectorNames(), Does.Contain("Listed Civilian"), "TSFMC Industry crew are in the sector records.");
            Assert.That(Targets(), Does.Contain("Listed Civilian"), "TSFMC Industry crew can be bounty targets.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2139: an open maintenance panel took alt-click from the machine's eject verb.</summary>
    [Test]
    public async Task OpenPanelLeavesAltClickToTheMachine()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var machine = entMan.SpawnAttachedTo("ChemMaster", map.GridCoords);
            Assert.That(server.System<ItemSlotsSystem>().TryInsert(machine, SharedChemMaster.InputSlotName,
                entMan.SpawnAttachedTo("Beaker", map.GridCoords), null), Is.True);
            Assert.That(server.System<SharedWiresSystem>().TogglePanel(machine, entMan.GetComponent<WiresPanelComponent>(machine), true), Is.True);

            var verbs = server.System<VerbSystem>().GetLocalVerbs(machine, human, typeof(AlternativeVerb), force: true);
            var panel = Loc.GetString("wires-panel-verb-view-panel");
            Assert.That(verbs.Select(verb => verb.Text), Does.Contain(panel));
            Assert.That(verbs.First().Category, Is.EqualTo(VerbCategory.Eject));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2101: anyone could change the voice a harpy sings with.</summary>
    [Test]
    public async Task OnlyTheHarpyPicksItsStyle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var harpy = entMan.SpawnAttachedTo("MobHarpy", map.GridCoords);
            var other = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            int Styles(EntityUid user) => server.System<VerbSystem>()
                .GetLocalVerbs(harpy, user, typeof(AlternativeVerb), force: true)
                .Count(verb => verb.Category == VerbCategory.InstrumentStyle);

            Assert.That(Styles(harpy), Is.GreaterThan(1));
            Assert.That(Styles(other), Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Drifting garbage that hits something another handler of the collision already deleted.</summary>
    [Test]
    public async Task GarbageSurvivesHittingADeletedWall()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var garbage = entMan.Spawn(Garbage, new MapCoordinates(50, 50, map.MapId));
            var wall = entMan.Spawn(Wall, new MapCoordinates(50, 50, map.MapId));
            var ourBody = entMan.GetComponent<PhysicsComponent>(garbage);
            var wallBody = entMan.GetComponent<PhysicsComponent>(wall);
            var ourFixture = entMan.GetComponent<FixturesComponent>(garbage).Fixtures["fix1"];
            var wallFixture = entMan.GetComponent<FixturesComponent>(wall).Fixtures["fix1"];
            entMan.DeleteEntity(wall);

            // The engine keeps the event's constructor to itself.
            var create = typeof(StartCollideEvent).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
            var points = Activator.CreateInstance(create.GetParameters()[8].ParameterType);
            var collide = (StartCollideEvent) create.Invoke(new object?[]
            {
                garbage, wall, "fix1", "fix1", ourFixture, wallFixture, ourBody, wallBody, points, 0, Vector2.Zero,
            });

            Assert.DoesNotThrow(() => entMan.EventBus.RaiseLocalEvent(garbage, ref collide));
            Assert.That(entMan.EntityExists(garbage), Is.True);
            entMan.DeleteEntity(garbage);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A grappling hook that lands after its gun went to another map, as on a ship in FTL, lets go of it.</summary>
    [Test]
    public async Task HookLandingOnAnotherMapLetsGo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var here = await pair.CreateTestMap();
        var there = await pair.CreateTestMap();
        EntityUid gun = default;
        EntityUid hook = default;

        await server.WaitAssertion(() =>
        {
            gun = entMan.Spawn("WeaponGrapplingGun", new MapCoordinates(0, 0, there.MapId));
            hook = entMan.Spawn("GrapplingHook", new MapCoordinates(2, 0, here.MapId));
            var wall = entMan.Spawn(Wall, new MapCoordinates(2, 0, here.MapId));
            entMan.GetComponent<ProjectileComponent>(hook).Weapon = gun;
            entMan.GetComponent<GrapplingGunComponent>(gun).Projectile = hook;

            var embed = new ProjectileEmbedEvent(null, gun, wall);
            Assert.DoesNotThrow(() => entMan.EventBus.RaiseLocalEvent(hook, ref embed));
            Assert.That(entMan.GetComponent<GrapplingGunComponent>(gun).Projectile, Is.Null);
            Assert.That(entMan.HasComponent<JointComponent>(gun), Is.False);
            entMan.DeleteEntity(wall);
        });

        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(hook), Is.True, "The hook was left behind.");
            entMan.DeleteEntity(gun);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Parts a part exchanger takes out of a machine frame go into the exchanger, not onto the floor.</summary>
    [Test]
    public async Task ReplacedFramePartsGoIntoTheExchanger()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var containers = server.System<SharedContainerSystem>();
            var frame = entMan.SpawnAttachedTo("MachineFrame", map.GridCoords);
            var exchanger = entMan.SpawnAttachedTo("RPED", map.GridCoords);
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var parts = entMan.GetComponent<MachineFrameComponent>(frame);
            var storage = entMan.GetComponent<StorageComponent>(exchanger);

            Assert.That(containers.Insert(entMan.SpawnAttachedTo("AutolatheMachineCircuitboard", map.GridCoords), parts.BoardContainer), Is.True);
            var old = new List<EntityUid>();
            for (var i = 0; i < 3; i++)
            {
                var part = entMan.SpawnAttachedTo("MatterBinStockPart", map.GridCoords);
                old.Add(part);
                Assert.That(containers.Insert(part, parts.PartContainer), Is.True);
                Assert.That(containers.Insert(entMan.SpawnAttachedTo("AdvancedMatterBinStockPart", map.GridCoords), storage.Container), Is.True);
            }

            server.System<MachineFrameSystem>().RegenerateProgress(parts);

            var done = new ExchangerDoAfterEvent();
            var args = new DoAfterArgs(entMan, user, TimeSpan.Zero, done, exchanger, target: frame, used: exchanger);
            done.DoAfter = new Content.Shared.DoAfter.DoAfter(0, args, TimeSpan.Zero);
            entMan.EventBus.RaiseLocalEvent(exchanger, done);

            // The old parts may have been stacked together on the way in.
            foreach (var part in old)
            {
                if (entMan.EntityExists(part) && entMan.GetComponent<StackComponent>(part).Count > 0)
                    Assert.That(storage.Container.Contains(part), Is.True, "A part taken out of the frame was left on the floor.");
            }

            Assert.That(storage.Container.ContainedEntities
                .Where(part => entMan.GetComponent<MetaDataComponent>(part).EntityPrototype?.ID == "MatterBinStockPart")
                .Sum(part => entMan.GetComponent<StackComponent>(part).Count), Is.EqualTo(3));
            Assert.That(parts.PartContainer.ContainedEntities
                .Count(part => entMan.GetComponent<MetaDataComponent>(part).EntityPrototype?.ID == "AdvancedMatterBinStockPart"), Is.EqualTo(3));
        });

        await pair.CleanReturnAsync();
    }
}
