#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._WG.AdsIncursion.Systems;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Hailing;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.NPC.HTN;
using Content.Server.Power.Components;
using Content.Client._WG.Encounters;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.Hailing;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Content.Shared.Shuttles.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.AdsIncursion;

/// <summary>
/// Interrogating zones, as every ADS ship has: a player ship in the zone is never fired on or warned until it says it is a
/// threat when hailed, or fires on the ship. The ADS crews go bare, armed from slots that need no clothing.
/// </summary>
public sealed class WGAdsInterrogationTest : WGAdsTestBase
{
    private const string Interrogator = "WGTestAdsInterrogator";

    /// <summary>Where the player's ship lies, well clear of the sector's cells in use.</summary>
    private static readonly Vector2 At = new(9000f, 9000f);

    [TestPrototypes]
    private const string Prototypes = @"
- type: wgEncounter
  id: WGTestAdsInterrogator
  name: wg-ads-name-sentinel
  start: Manual
  lifetime: Persistent
  icon: Shield
  ships:
  - key: lead
    vessel: WGDredger
    side: ads
    distress: false
    deckhands: 0
    captain: false
    roles: [ WGCrewPilot, WGCrewGunner ]
    evades: false
    warnRange: 1200
    attackRange: 700
    zoneLines: wg-ads-zone
    zoneTargets: Interrogate
    objectives:
    - kind: Hold
";

    /// <summary>An interrogating ship 400 m from the test player's ship, which has a powered helm the player has open.</summary>
    private sealed class Scene
    {
        public EntityUid Encounter;
        public EntityUid PlayerShip;
        public EntityUid Helm;
        public WGEncounterShipState Ship = default!;
    }

    /// <summary>Puts the player at the helm of a small ship and starts an interrogating ship inside both its zones. With <paramref name="fire"/> the player's ship has fired on it first.</summary>
    private async Task<Scene> Setup(bool fire = false)
    {
        await StartAds();
        var scene = new Scene();
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var grid = maps.CreateGridEntity(MapData.MapId);
            scene.PlayerShip = grid.Owner;
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x < 3; x++)
            {
                for (var y = 0; y < 3; y++)
                {
                    tiles.Add((new Vector2i(x, y), new Tile(1)));
                }
            }

            maps.SetTiles(grid, tiles);
            Server.System<MetaDataSystem>().SetEntityName(scene.PlayerShip, "Test Hauler");
            Place(scene.PlayerShip, At);
            scene.Helm = SEntMan.SpawnAttachedTo("ComputerShuttle", new EntityCoordinates(scene.PlayerShip, new Vector2(1.5f, 0.5f)));
            Power(scene.Helm);
            Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, new EntityCoordinates(scene.PlayerShip, new Vector2(1.5f, 1.5f)));
        });

        await RunTicks(5);
        await Server.WaitPost(() => ui.OpenUi(scene.Helm, ShuttleConsoleUiKey.Key, SPlayer));
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(scene.Helm, ShuttleConsoleUiKey.Key, SPlayer), Is.True, "The player needs the helm open to hold a call.");
            var proto = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(Interrogator);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(proto, new MapCoordinates(At + new Vector2(400f, 0f), MapData.MapId),
                out scene.Encounter), Is.True);
            scene.Ship = SEntMan.GetComponent<WGEncounterComponent>(scene.Encounter).Ships["lead"];
            Assert.That(scene.Ship.ZoneTargets, Is.EqualTo(WGEncounterZoneTargets.Interrogate));
            var helms = SEntMan.EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
            while (helms.MoveNext(out var helm, out _, out var xform))
            {
                if (xform.GridUid == scene.Ship.Grid)
                    Power(helm);
            }

            if (fire)
                Assert.That(Server.System<WGCrewAlertSystem>().ReportIncomingFire(scene.Ship.Grid, scene.Ship.Group, scene.PlayerShip), Is.True);
        });

        return scene;
    }

    /// <summary>Powers a console at once; the power update is throttled.</summary>
    private void Power(EntityUid console)
    {
        var power = SEntMan.GetComponent<ApcPowerReceiverComponent>(console);
        power.NeedsPower = false;
        power.Powered = true;
    }

    /// <summary>Waits for the interrogation to ring at the player's helm, checking the ship is left alone meanwhile, and answers it.</summary>
    private async Task AnswerHail(Scene scene)
    {
        var hailing = Server.System<HailingSystem>();
        await WaitUntilServer(() => hailing.GetState(scene.Helm) == HailState.Ringing, 600);
        await Server.WaitAssertion(() =>
        {
            AssertLeftAlone(scene, "While it is asked");
            Assert.That(scene.Ship.Strangers, Does.Contain(scene.PlayerShip));
            Assert.That(Server.System<WGEncounterInterrogationSystem>().IsAsking(scene.Ship, scene.PlayerShip), Is.True);
            hailing.Answer(scene.Helm, SPlayer, true);
            var hail = SEntMan.GetComponent<HailConsoleComponent>(scene.Helm);
            Assert.That(hail.Options, Is.Empty, "The ADS scans before offering a choice.");
            Assert.That(hail.Log.Where(line => !line.Own).Select(line => line.Text),
                Is.EqualTo(new[] { Loc.GetString("wg-ads-zone-hail-scanning") }));
        });

        await WaitUntilServer(() =>
        {
            var hail = SEntMan.GetComponent<HailConsoleComponent>(scene.Helm);
            return hail.Options.Select(option => option.Id).SequenceEqual(
                       new[] { WGEncounterInterrogationSystem.Yes, WGEncounterInterrogationSystem.No })
                   && hail.Log.Any(line => !line.Own && line.Text == Loc.GetString("wg-ads-zone-hail-question"));
        }, 180);
        await Server.WaitAssertion(() =>
        {
            var hail = SEntMan.GetComponent<HailConsoleComponent>(scene.Helm);
            Assert.That(hail.Options.Select(option => option.Id),
                Is.EqualTo(new[] { WGEncounterInterrogationSystem.Yes, WGEncounterInterrogationSystem.No }));
            Assert.That(hail.Options.Select(option => option.Text),
                Is.EqualTo(new[] { Loc.GetString("wg-ads-zone-hail-yes"), Loc.GetString("wg-ads-zone-hail-no") }));
            Assert.That(hail.Log.Where(line => !line.Own).Select(line => line.Text),
                Does.Contain(Loc.GetString("wg-ads-zone-hail-question")), "The question is put down the channel.");
        });

        // Waiting on an answer, the ship still holds its fire.
        await RunTicks(120);
        await Server.WaitAssertion(() => AssertLeftAlone(scene, "While the answer is awaited"));
    }

    /// <summary>The ship is neither fired on nor warned, by this ship or its side.</summary>
    private void AssertLeftAlone(Scene scene, string when)
    {
        var encounter = SEntMan.GetComponent<WGEncounterComponent>(scene.Encounter);
        Assert.That(scene.Ship.Engaged, Is.Empty, $"{when} it is not engaged.");
        Assert.That(scene.Ship.Warned, Is.Empty, $"{when} it gets no warning lines.");
        Assert.That(encounter.Hailed, Is.Empty, $"{when} nobody on the side warns it.");
        Assert.That(Server.System<WGCrewAlertSystem>().GetHostileShips(scene.Ship.Grid, scene.Ship.Group), Is.Empty,
            $"{when} the crew has no hostile ship to fire on.");
    }

    private async Task Cleanup(Scene scene)
    {
        await Server.WaitPost(() =>
        {
            Disembark();
            Server.System<WGEncounterSystem>().End(scene.Encounter);
            SEntMan.DeleteEntity(scene.PlayerShip);
        });
        await RunTicks(10);
    }

    /// <summary>A stranger inside both zones is not fired on or warned; it is hailed, and answering YES declares it a threat the zone then engages.</summary>
    [Test]
    public async Task StrangerIsAskedAndYesMakesItATarget()
    {
        var scene = await Setup();
        await AnswerHail(scene);
        await Server.WaitAssertion(() =>
        {
            var hailing = Server.System<HailingSystem>();
            Assert.That(hailing.Choose(scene.Helm, SPlayer, WGEncounterInterrogationSystem.Yes), Is.True);
            Assert.That(scene.Ship.Declared, Does.Contain(scene.PlayerShip), "YES declares the ship a threat.");
            Assert.That(SEntMan.GetComponent<HailConsoleComponent>(scene.Helm).Log.Select(line => line.Text),
                Does.Contain(Loc.GetString("wg-ads-zone-hail-declared")));
        });

        // The channel closes a few seconds after the answer, on the system's once-a-second pass.
        await WaitUntilServer(() => Server.System<HailingSystem>().GetState(scene.Helm) == null, 600);
        await Server.WaitAssertion(() =>
        {
            Assert.That(scene.Ship.Engaged, Does.Contain(scene.PlayerShip), "A declared threat in the attack zone is engaged.");
            Assert.That(Server.System<WGCrewAlertSystem>().GetHostileShips(scene.Ship.Grid, scene.Ship.Group), Does.Contain(scene.PlayerShip));
            Assert.That(Server.System<HailingSystem>().GetState(scene.Helm), Is.Null, "The channel is closed once the answer is in.");
            Assert.That(scene.Ship.Strangers, Is.Empty, "A declared threat is not asked again.");
        });

        await Cleanup(scene);
    }

    /// <summary>A living Tajaran, xeno or Chimera aboard a ship is identified by the ADS hail, then engaged after a short grace period.</summary>
    [TestCase("MobTajaran", "wg-ads-zone-hail-tajaran")]
    [TestCase("CMXenoDrone", "wg-ads-zone-hail-hostile-lifeform")]
    [TestCase("MobLetoferolHorror", "wg-ads-zone-hail-hostile-lifeform")]
    [TestCase("MobLetoferolBeast", "wg-ads-zone-hail-hostile-lifeform")] // Even the mobs aren't safe teehee
    public async Task LifeformIsAutomaticallyDeclaredThreat(string prototype, string resultLine)
    {
        var scene = await Setup();
        await Server.WaitAssertion(() =>
            Server.System<SharedTransformSystem>().SetWorldPosition(scene.PlayerShip, At - new Vector2(500f, 0f)));

        EntityUid lifeform = default;
        await Server.WaitAssertion(() =>
        {
            lifeform = SEntMan.SpawnAtPosition(prototype, new EntityCoordinates(scene.PlayerShip, new Vector2(0.5f, 0.5f)));
        });

        var hailing = Server.System<HailingSystem>();
        await WaitUntilServer(() => hailing.GetState(scene.Helm) == HailState.Ringing, 600);
        await Server.WaitAssertion(() =>
        {
            AssertLeftAlone(scene, "While it is asked");
            hailing.Answer(scene.Helm, SPlayer, true);

            var hail = SEntMan.GetComponent<HailConsoleComponent>(scene.Helm);
            Assert.That(hail.Options, Is.Empty, "The ADS does not offer a choice after detecting a hostile lifeform.");
            Assert.That(hail.Log.Where(line => !line.Own).Select(line => line.Text).ToArray(),
                Is.EqualTo(new[] { Loc.GetString("wg-ads-zone-hail-scanning") }));
            Assert.That(scene.Ship.Declared, Does.Not.Contain(scene.PlayerShip), "A scan has not declared its result yet.");
        });

        await WaitUntilServer(() =>
            SEntMan.GetComponent<HailConsoleComponent>(scene.Helm).Log.Any(line =>
                !line.Own && line.Text == Loc.GetString(resultLine)), 180);
        await Server.WaitAssertion(() =>
        {
            var hail = SEntMan.GetComponent<HailConsoleComponent>(scene.Helm);
            Assert.That(hail.Log.Where(line => !line.Own).Select(line => line.Text).ToArray(),
                Is.EqualTo(new[]
                {
                    Loc.GetString("wg-ads-zone-hail-scanning"),
                    Loc.GetString(resultLine),
                }));
            Assert.That(scene.Ship.Declared, Does.Contain(scene.PlayerShip), "The matching scan result declares the vessel a threat.");
        });

        await WaitUntilServer(() => hailing.GetState(scene.Helm) == null, 600);
        await Server.WaitAssertion(() => AssertLeftAlone(scene, "After the hail closes, during the scan grace period"));
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<WGCrewAlertSystem>().GetHostileShips(scene.Ship.Grid, scene.Ship.Group),
                Does.Contain(scene.PlayerShip), "Grace expiry gives the crew an attack directive against the detected vessel.");
            Assert.That(Server.System<WGCrewObjectiveSystem>().AttackTarget(scene.Ship.Grid, scene.Ship.Group),
                Is.EqualTo(scene.PlayerShip), "The ship's active directive is to attack the detected vessel.");
            Assert.That(scene.Ship.Engaged, Does.Contain(scene.PlayerShip), "A detected Tajaran is engaged beyond the ship's attack range.");
            Assert.That(scene.Ship.Warned, Does.Not.ContainKey(scene.PlayerShip), "The declared vessel is attacked instead of warned to withdraw.");
        });
        var markerGrid = SEntMan.GetNetEntity(scene.Ship.Grid);
        await RunSeconds(2);
        await PoolManager.WaitUntil(Client, () =>
            Client.System<WGEncounterMarkerClientSystem>().Markers.Any(marker => marker.Grid == markerGrid && marker.Attacking), 180);
        await Server.WaitPost(() => SEntMan.DeleteEntity(lifeform));
        await Cleanup(scene);
    }

    /// <summary>Critical Tajara, xenos and Chimera count as detected lifeforms, but dead ones do not.</summary>
    [Test]
    public async Task CriticalLifeformsAreDetectedAndDeadOnesIgnored()
    {
        var scene = await Setup();
        await Server.WaitAssertion(() =>
        {
            var scan = Server.System<WGAdsThreatScanSystem>();
            var mobState = Server.System<MobStateSystem>();
            foreach (var (prototype, rule) in new[]
                     {
                         ("MobTajaran", "Tajaran"),
                         ("CMXenoDrone", "HostileLifeform"),
                         ("MobLetoferolHorror", "HostileLifeform"),
                     })
            {
                var lifeform = SEntMan.SpawnAtPosition(prototype,
                    new EntityCoordinates(scene.PlayerShip, new Vector2(0.5f, 0.5f)));
                mobState.ChangeMobState(lifeform, MobState.Critical);
                Assert.That(scan.Scan(scene.PlayerShip)?.Id, Is.EqualTo(rule),
                    $"A critical {prototype} is detected.");

                mobState.ChangeMobState(lifeform, MobState.Dead);
                Assert.That(scan.Scan(scene.PlayerShip), Is.Null,
                    $"A dead {prototype} is not detected.");
            }
        });

        await Cleanup(scene);
    }

    /// <summary>A Tajaran in closed entity storage is hidden from the ADS scan until the storage opens.</summary>
    [Test]
    public async Task ClosedLockerShieldsTajaranFromAdsScan()
    {
        var scene = await Setup();
        await Server.WaitAssertion(() =>
        {
            var tajaran = SEntMan.SpawnAtPosition("MobTajaran",
                new EntityCoordinates(scene.PlayerShip, new Vector2(0.5f, 0.5f)));
            var locker = SEntMan.SpawnAtPosition("ClosetMaintenance",
                new EntityCoordinates(scene.PlayerShip, new Vector2(1.5f, 0.5f)));
            var storage = Server.System<SharedEntityStorageSystem>();
            var scan = Server.System<WGAdsThreatScanSystem>();

            Assert.That(scan.Scan(scene.PlayerShip)?.Id, Is.EqualTo("Tajaran"));
            Assert.That(storage.Insert(tajaran, locker), Is.True);
            Assert.That(scan.Scan(scene.PlayerShip), Is.Null, "A closed locker hides its occupant.");

            storage.OpenStorage(locker);
            Assert.That(scan.Scan(scene.PlayerShip)?.Id, Is.EqualTo("Tajaran"), "Opening the locker exposes its occupant.");
            storage.Remove(tajaran, locker);
            SEntMan.DeleteEntity(locker);
            SEntMan.DeleteEntity(tajaran);
        });

        await Cleanup(scene);
    }

    /// <summary>Answering NO leaves the ship alone and puts it on the cleared cooldown; masking its IFF after changes nothing.</summary>
    [Test]
    public async Task NoLeavesItAloneOnCooldown()
    {
        var scene = await Setup();
        await AnswerHail(scene);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<HailingSystem>().Choose(scene.Helm, SPlayer, WGEncounterInterrogationSystem.No), Is.True);
            var encounter = SEntMan.GetComponent<WGEncounterComponent>(scene.Encounter);
            Assert.That(scene.Ship.Declared, Is.Empty);
            Assert.That(encounter.Interrogated.TryGetValue(scene.PlayerShip, out var until), Is.True, "NO puts the ship on cooldown.");
            Assert.That(until, Is.GreaterThanOrEqualTo(STiming.CurTime + WGEncounterInterrogationSystem.ClearedCooldown - TimeSpan.FromSeconds(1)));
            Assert.That(SEntMan.GetComponent<HailConsoleComponent>(scene.Helm).Log.Select(line => line.Text),
                Does.Contain(Loc.GetString("wg-ads-zone-hail-cleared")));
        });

        await RunTicks(300);
        await Server.WaitAssertion(() =>
        {
            AssertLeftAlone(scene, "Cleared");
            Assert.That(Server.System<HailingSystem>().GetState(scene.Helm), Is.Null, "It is not asked again while on cooldown.");
            Server.System<ShuttleSystem>().AddIFFFlag(scene.PlayerShip, IFFFlags.HideLabel);
        });

        await RunTicks(150);
        await Server.WaitAssertion(() => AssertLeftAlone(scene, "Cleared and running dark"));
        await Cleanup(scene);
    }

    /// <summary>
    /// An attacker its crew left alone is not shot the moment they come back aboard: it is warned through the boarding
    /// grace, then engaged (feedback #499).
    /// </summary>
    [Test]
    public async Task ReboardedAttackerIsWarnedBeforeTheGuns()
    {
        var scene = await Setup(fire: true);
        await RunTicks(150);
        await Server.WaitAssertion(() => Assert.That(scene.Ship.Engaged, Does.Contain(scene.PlayerShip), "The attacker is engaged."));

        // Empty, the hull is nobody's ship to fight.
        await Server.WaitPost(Disembark);
        await RunTicks(90);
        await Server.WaitAssertion(() => Assert.That(scene.Ship.Engaged, Is.Empty, "An empty hull stays engaged."));

        await Server.WaitPost(() => Server.System<SharedTransformSystem>().SetCoordinates(SPlayer,
            new EntityCoordinates(scene.PlayerShip, new Vector2(1.5f, 1.5f))));
        await RunTicks(150);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<WGEncounterZoneSystem>().JustReboarded(scene.PlayerShip), Is.True, "Coming back aboard started no grace.");
            Assert.That(scene.Ship.Engaged, Is.Empty, "The ship opened fire the moment its crew came back aboard.");
            Assert.That(scene.Ship.Warned, Does.ContainKey(scene.PlayerShip), "The crew got no warning first.");
        });

        await RunSeconds((float) WGEncounterZoneSystem.BoardingGrace.TotalSeconds + 3f);
        await Server.WaitAssertion(() => Assert.That(scene.Ship.Engaged, Does.Contain(scene.PlayerShip), "The grace never ran out."));
        await Cleanup(scene);
    }

    /// <summary>A released vessel is no longer a fire target, and removing its attack order leaves other orders paused.</summary>
    [Test]
    public async Task ReleasingVesselClearsItsThreatAndPreservesPausedOrders()
    {
        var scene = await Setup(fire: true);
        var alerts = Server.System<WGCrewAlertSystem>();
        var objectives = Server.System<WGCrewObjectiveSystem>();

        await Server.WaitAssertion(() =>
        {
            Assert.That(alerts.GetHostileShips(scene.Ship.Grid, scene.Ship.Group), Does.Contain(scene.PlayerShip));
            Assert.That(alerts.FiredShipGuns(scene.Ship.Grid, scene.Ship.Group, scene.PlayerShip), Is.True);

            Assert.That(objectives.SetQueue(scene.Ship.Grid, scene.Ship.Group, new List<WGCrewObjective>
            {
                new() { Kind = WGCrewObjectiveKind.Attack, Target = SEntMan.GetNetEntity(scene.PlayerShip), Range = 100f },
                new() { Kind = WGCrewObjectiveKind.Hold },
            }), Is.True);
            objectives.Control(scene.Ship.Grid, scene.Ship.Group, WGCrewSetupAction.Pause);
            Assert.That(objectives.RemoveAttackTarget(scene.Ship.Grid, scene.Ship.Group, scene.PlayerShip), Is.True);
            Assert.That(objectives.QueueStatus(scene.Ship.Grid, scene.Ship.Group), Is.EqualTo("paused"));
            Assert.That(objectives.TryGetQueue(scene.Ship.Grid, scene.Ship.Group, out var remaining), Is.True);
            Assert.That(remaining.Select(item => item.Kind), Is.EqualTo(new[] { WGCrewObjectiveKind.Hold }));

            alerts.ReleaseVessel(scene.Ship.Grid, scene.Ship.Group, scene.PlayerShip);
            Assert.That(alerts.GetHostileShips(scene.Ship.Grid, scene.Ship.Group), Does.Not.Contain(scene.PlayerShip));
            Assert.That(alerts.FiredShipGuns(scene.Ship.Grid, scene.Ship.Group, scene.PlayerShip), Is.False);
            Assert.That(alerts.IsAttacker(scene.Ship.Grid, scene.PlayerShip), Is.False);
        });

        await Cleanup(scene);
    }

    /// <summary>A ship that fires on an interrogating ship is engaged at once, with no question put.</summary>
    [Test]
    public async Task AttackerIsEngagedWithoutAHail()
    {
        var scene = await Setup(fire: true);
        await RunTicks(150);
        await Server.WaitAssertion(() =>
        {
            Assert.That(scene.Ship.Engaged, Does.Contain(scene.PlayerShip), "An attacker in the attack zone is engaged.");
            Assert.That(Server.System<WGCrewAlertSystem>().GetHostileShips(scene.Ship.Grid, scene.Ship.Group), Does.Contain(scene.PlayerShip));
            Assert.That(Server.System<HailingSystem>().GetState(scene.Helm), Is.Null, "An attacker is not asked.");
            Assert.That(Server.System<WGEncounterInterrogationSystem>().IsAsking(scene.Ship, scene.PlayerShip), Is.False);
            Assert.That(scene.Ship.Strangers, Is.Empty);
        });

        await Cleanup(scene);
    }

    /// <summary>A vessel attacked by one ADS ship remains a stranger to another and is hailed and scanned.</summary>
    [Test]
    public async Task PreviousAttackerIsHailedByAnotherAdsShip()
    {
        var scene = await Setup(fire: true);
        EntityUid otherEncounter = default;
        WGEncounterShipState otherShip = default!;

        await Server.WaitAssertion(() =>
        {
            var threatScan = Server.System<WGAdsThreatScanSystem>();
            Assert.That(threatScan.IsKnownHostile(scene.PlayerShip), Is.True);
            Server.System<WGCrewAlertSystem>().StandDown(scene.Ship.Grid, scene.Ship.Group);
            scene.Ship.Engaged.Clear();
            scene.Ship.Declared.Clear();
            Server.System<SharedTransformSystem>().SetWorldPosition(
                scene.Ship.Grid, At + new Vector2(4000f, 0f));

            var proto = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(Interrogator);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(
                proto, new MapCoordinates(At + new Vector2(400f, 0f), MapData.MapId), out otherEncounter), Is.True);

            otherShip = SEntMan.GetComponent<WGEncounterComponent>(otherEncounter).Ships["lead"];
            var helms = SEntMan.EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
            while (helms.MoveNext(out var helm, out _, out var xform))
            {
                if (xform.GridUid == otherShip.Grid)
                    Power(helm);
            }

            Assert.That(threatScan.HasAttacked(otherShip.Grid, scene.PlayerShip), Is.False,
                "The attack record belongs only to the ADS grid that was attacked.");
            Assert.That(threatScan.IsKnownHostile(scene.PlayerShip), Is.True,
                "The attacker is known round-wide for scan recognition.");
        });

        var otherScene = new Scene
        {
            Encounter = otherEncounter,
            PlayerShip = scene.PlayerShip,
            Helm = scene.Helm,
            Ship = otherShip,
        };
        var hailing = Server.System<HailingSystem>();
        await WaitUntilServer(() => hailing.GetState(otherScene.Helm) == HailState.Ringing, 600);
        await Server.WaitAssertion(() =>
        {
            Assert.That(otherShip.Declared, Is.Empty, "The other ADS ship has not identified the attacker yet.");
            Assert.That(otherShip.Engaged, Is.Empty);
            hailing.Answer(otherScene.Helm, SPlayer, true);
            var hail = SEntMan.GetComponent<HailConsoleComponent>(otherScene.Helm);
            Assert.That(hail.Options, Is.Empty, "A remembered attacker is scanned before it is declared hostile.");
            Assert.That(otherShip.Declared, Is.Empty, "The ship waits for its scan result before declaring hostility.");
            Assert.That(hail.Log.Where(line => !line.Own).Select(line => line.Text),
                Is.EqualTo(new[] { Loc.GetString("wg-ads-zone-hail-scanning") }));
        });

        await WaitUntilServer(() =>
            SEntMan.GetComponent<HailConsoleComponent>(otherScene.Helm).Log.Any(line =>
                !line.Own && line.Text == Loc.GetString("wg-ads-zone-hail-attacker")), 180);
        await Server.WaitAssertion(() =>
        {
            Assert.That(otherShip.Declared, Does.Contain(scene.PlayerShip),
                "The other ADS ship declares the attacker after its scan.");
            Assert.That(SEntMan.GetComponent<HailConsoleComponent>(otherScene.Helm).Log
                    .Where(line => !line.Own).Select(line => line.Text),
                Is.EqualTo(new[]
                {
                    Loc.GetString("wg-ads-zone-hail-scanning"),
                    Loc.GetString("wg-ads-zone-hail-attacker"),
                }));
        });

        await WaitUntilServer(() => hailing.GetState(otherScene.Helm) == null, 600);
        await Server.WaitPost(() => Server.System<WGEncounterSystem>().End(otherEncounter));
        await Cleanup(scene);
    }

    /// <summary>A remembered ADS attacker is engaged when it returns to the warning zone, without another hail.</summary>
    [Test]
    public async Task PreviousAttackerIsEngagedOnWarningZoneReentry()
    {
        var scene = await Setup(fire: true);
        var alerts = Server.System<WGCrewAlertSystem>();
        var transform = Server.System<SharedTransformSystem>();

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<WGAdsThreatScanSystem>().HasAttacked(scene.Ship.Grid, scene.PlayerShip), Is.True);
            alerts.StandDown(scene.Ship.Grid, scene.Ship.Group);
            scene.Ship.Engaged.Clear();
            scene.Ship.Declared.Clear();
            transform.SetWorldPosition(scene.PlayerShip, At - new Vector2(2000f, 0f));
        });

        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That((transform.GetWorldPosition(scene.PlayerShip) - (At - new Vector2(2000f, 0f))).Length(),
                Is.LessThan(1f), "The attacker has left the warning zone.");
            Assert.That(scene.Ship.Strangers, Does.Not.Contain(scene.PlayerShip));
            transform.SetWorldPosition(scene.PlayerShip, At - new Vector2(500f, 0f));
        });

        await WaitUntilServer(() => scene.Ship.Engaged.Contains(scene.PlayerShip), 600);
        await Server.WaitAssertion(() =>
        {
            Assert.That(scene.Ship.Declared, Does.Contain(scene.PlayerShip),
                "A remembered attacker is declared hostile on entering the warning zone.");
            Assert.That(Server.System<WGCrewObjectiveSystem>().AttackTarget(scene.Ship.Grid, scene.Ship.Group),
                Is.EqualTo(scene.PlayerShip), "The ADS ship immediately receives an attack order.");
            Assert.That(scene.Ship.Warned, Does.Not.ContainKey(scene.PlayerShip),
                "The ADS warns strangers, not a remembered attacker.");
            Assert.That(Server.System<HailingSystem>().GetState(scene.Helm), Is.Null,
                "The ADS does not hail a previously engaged attacker.");
        });

        await Cleanup(scene);
    }

    /// <summary>The ADS zones interrogate, its loadouts carry no clothing, and its bare automatons draw their guns from their slots and are never suited, even at a post with no air.</summary>
    [Test]
    public async Task AdsCrewsAreBareRobotsThatStillFight()
    {
        await StartAds();
        var loadouts = new (ProtoId<WGCrewRolePrototype> Role, string Gear)[]
        {
            (WGCrewRoles.Deckhand, "WGCrewAdsUnit"),
            (WGCrewRoles.Pilot, "WGCrewAdsOfficer"),
            (WGCrewRoles.Marine, "WGCrewAdsSentry"),
        };
        EntityUid deck = default, control = default;
        var mobs = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            foreach (var id in new[] { "WGAdsNode", "WGAdsSentinel", "WGAdsSweep", "WGAdsInterdictor", "WGAdsDeployment" })
            {
                Assert.That(prototypes.Index<WGEncounterPrototype>(id).Ships.All(ship => ship.ZoneTargets == WGEncounterZoneTargets.Interrogate),
                    Is.True, $"{id} interrogates");
            }

            foreach (var (_, gear) in loadouts)
            {
                Assert.That(prototypes.Index<StartingGearPrototype>(gear).Equipment.Keys, Is.SubsetOf(new[] { "belt", "back" }),
                    $"{gear} carries weapons only");
            }

            // A bare grid has no air: every post on it is in vacuum.
            deck = SpawnGrid(At + new Vector2(0f, 3000f), "Test Vacuum Deck");
            var crew = Server.System<WGCrewSystem>();
            foreach (var (role, gear) in loadouts)
            {
                var mob = crew.SpawnCrewman(role, new EntityCoordinates(deck, new Vector2(0.5f)), "ads-bare", gear, "WGMobCrewBodyIpc");
                Assert.That(mob, Is.Not.Null, gear);
                mobs.Add(mob!.Value);
            }

            control = crew.SpawnCrewman(WGCrewRoles.Deckhand, new EntityCoordinates(deck, new Vector2(0.5f)), "ads-control")!.Value;
            foreach (var mob in mobs.Append(control))
            {
                SEntMan.GetComponent<HTNComponent>(mob).Enabled = false;
            }

            var inventory = Server.System<InventorySystem>();
            var eva = Server.System<Content.Server._WG.Numob.MobEvaSystem>();
            Assert.That(SEntMan.HasComponent<WGCrewVoidKitComponent>(control), Is.True, "Control: a human at the post is suited.");
            foreach (var mob in mobs)
            {
                Assert.That(eva.IsImmune(mob), Is.True, "The automaton needs no air.");
                Assert.That(SEntMan.HasComponent<WGCrewVoidKitComponent>(mob), Is.False, "An automaton is never suited.");
                foreach (var slot in new[] { "jumpsuit", "shoes", "gloves", "outerClothing", "head", "mask" })
                {
                    Assert.That(inventory.TryGetSlotEntity(mob, slot, out _), Is.False, $"{SEntMan.ToPrettyString(mob)} wears nothing in {slot}");
                }

                Assert.That(inventory.TryGetSlotEntity(mob, "belt", out _), Is.True, "The sidearm is on the belt.");
                Assert.That(Server.System<Content.Server._WG.Numob.MobInventorySystem>().TryDraw(mob), Is.True, "The crewman can draw a gun.");
            }
        });

        await Server.WaitPost(() =>
        {
            foreach (var mob in mobs.Append(control))
            {
                SEntMan.DeleteEntity(mob);
            }

            SEntMan.DeleteEntity(deck);
        });
    }
}
