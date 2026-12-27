#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.ShipTactics;
using Content.Server._WG.Numob;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Storage.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Mono.Company;
using Content.Shared.Damage;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

/// <summary>A crew's gun holds fire while a ship it must spare is in its line; Reavers fire through strangers, never their own.</summary>
public sealed partial class WGCrewTest
{
    [Test]
    public async Task GunsHoldFireThroughBystandersUnlessHostileOrReckless()
    {
        var deck = await CreateDeck(new Vector2(500, 3900), 3, true);
        var target = await CreateDeck(new Vector2(600, 3900), 3, true);
        var bystander = await CreateDeck(new Vector2(550, 3900), 3, true);
        EntityUid gun = default;
        await Server.WaitAssertion(() =>
        {
            ConvoyCrew(deck, "WGCrewPilot", "line");
            gun = SEntMan.SpawnAttachedTo("WGTestCrewCannon", new EntityCoordinates(deck, new Vector2(1.5f, 1.5f)));
            for (var y = 0; y < 3; y++)
            {
                SEntMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(bystander, new Vector2(1.5f, y + 0.5f)));
            }
        });
        await RunTicks(5);

        var gunners = Server.System<WGGunnerDutySystem>();
        var xforms = Server.System<SharedTransformSystem>();
        MapCoordinates At() => xforms.ToMapCoordinates(new EntityCoordinates(target, new Vector2(1.5f, 1.5f)));
        await Server.WaitAssertion(() =>
        {
            Assert.That(gunners.ClearGuns(deck, "line", new List<EntityUid> { gun }, target, At()), Is.Empty,
                "A ship in the line of fire is spared.");
            xforms.SetCoordinates(bystander, new EntityCoordinates(MapData.MapUid, new Vector2(550, 3950)));
        });
        await RunTicks(Ticks(0.6));
        await Server.WaitAssertion(() =>
        {
            Assert.That(gunners.ClearGuns(deck, "line", new List<EntityUid> { gun }, target, At()), Is.EquivalentTo(new[] { gun }),
                "With the line clear the gun fires.");
            xforms.SetCoordinates(bystander, new EntityCoordinates(MapData.MapUid, new Vector2(550, 3900)));
            Server.System<WGCrewAlertSystem>().ReportShipThreat(deck, "line", bystander);
        });
        await RunTicks(Ticks(0.6));
        await Server.WaitAssertion(() =>
        {
            Assert.That(gunners.ClearGuns(deck, "line", new List<EntityUid> { gun }, target, At()), Is.EquivalentTo(new[] { gun }),
                "A hostile ship in the way is no reason to hold fire.");
        });

        var reaver = await CreateDeck(new Vector2(500, 3800), 3, true);
        var prey = await CreateDeck(new Vector2(600, 3800), 3, true);
        var bystanderTwo = await CreateDeck(new Vector2(550, 3800), 3, true);
        EntityUid reaverGun = default;
        await Server.WaitAssertion(() =>
        {
            reaverGun = SEntMan.SpawnAttachedTo("WGTestCrewCannon", new EntityCoordinates(reaver, new Vector2(1.5f, 1.5f)));
            for (var y = 0; y < 3; y++)
            {
                SEntMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(bystanderTwo, new Vector2(1.5f, y + 0.5f)));
            }

            SEntMan.EnsureComponent<Content.Shared._Mono.Company.CompanyComponent>(reaver).CompanyName = "WGAshfallReavers";
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            var at = xforms.ToMapCoordinates(new EntityCoordinates(prey, new Vector2(1.5f, 1.5f)));
            Assert.That(gunners.ClearGuns(reaver, "line", new List<EntityUid> { reaverGun }, prey, at), Is.EquivalentTo(new[] { reaverGun }),
                "The Reavers fire through a stranger in the way.");
            SEntMan.EnsureComponent<CompanyComponent>(bystanderTwo).CompanyName = "WGAshfallReavers";
        });
        await RunTicks(Ticks(0.6));
        await Server.WaitAssertion(() =>
        {
            var at = xforms.ToMapCoordinates(new EntityCoordinates(prey, new Vector2(1.5f, 1.5f)));
            Assert.That(gunners.ClearGuns(reaver, "line", new List<EntityUid> { reaverGun }, prey, at), Is.Empty,
                "But not through one of their own.");

            // In close: beside the prey, out of the line but inside the blast.
            xforms.SetCoordinates(bystanderTwo, new EntityCoordinates(MapData.MapUid, new Vector2(600, 3815)));
            Assert.That(gunners.ClearGuns(reaver, "line", new List<EntityUid> { reaverGun }, prey, at), Is.Empty,
                "Nor at a target one of their own is alongside, looked at afresh each time.");
            xforms.SetCoordinates(bystanderTwo, new EntityCoordinates(MapData.MapUid, new Vector2(600, 3840)));
            Assert.That(gunners.ClearGuns(reaver, "line", new List<EntityUid> { reaverGun }, prey, at), Is.EquivalentTo(new[] { reaverGun }));

            // A battery stands in its hub's line of fire on purpose.
            xforms.SetCoordinates(bystanderTwo, new EntityCoordinates(MapData.MapUid, new Vector2(550, 3800)));
            Server.System<WGShipTacticsSystem>().SetGuard(bystanderTwo, reaver);
        });
        await RunTicks(Ticks(0.6));
        await Server.WaitAssertion(() =>
        {
            var at = xforms.ToMapCoordinates(new EntityCoordinates(prey, new Vector2(1.5f, 1.5f)));
            Assert.That(gunners.ClearGuns(reaver, "line", new List<EntityUid> { reaverGun }, prey, at), Is.EquivalentTo(new[] { reaverGun }),
                "A stronghold's hub is not silenced by its own battery.");
        });
    }

    /// <summary>The fragments of a crew's round spare the allies the round spares.</summary>
    [Test]
    public async Task FragmentsSpareTheAlliesTheirRoundDoes()
    {
        var deck = await CreateDeck(new Vector2(500, 3700), 3, true);
        await Server.WaitAssertion(() =>
        {
            var crew = ConvoyCrew(deck, "WGCrewDeckhand", "flak", new Vector2(0.5f, 0.5f));
            var mate = ConvoyCrew(deck, "WGCrewDeckhand", "flak", new Vector2(2.5f, 2.5f));
            var protection = Server.System<WGCrewFriendlyFireSystem>();
            var round = SEntMan.Spawn(null, new MapCoordinates(new Vector2(520, 3700), MapData.MapId));
            var fragment = SEntMan.Spawn(null, new MapCoordinates(new Vector2(520, 3700), MapData.MapId));
            protection.InheritFire(round, fragment);
            Assert.That(SEntMan.HasComponent<WGCrewShipFireComponent>(fragment), Is.False, "A round no crew fired passes nothing on.");

            var firing = SEntMan.EnsureComponent<WGCrewShipFireComponent>(round);
            firing.Crew = crew;
            firing.Launched = true;
            protection.InheritFire(round, fragment);
            Assert.That(protection.Protected(fragment, mate), Is.True);
        });
    }

    /// <summary>
    /// A crew's mine set off beside an ally harms neither its walls nor its floor, small blast or large, while a
    /// stranger's ship, or an ally by a mine nobody laid, takes it in full.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task ACrewsMineBlastSparesItsAllies(bool small)
    {
        var y = small ? 3500 : 3400;
        var deck = await CreateDeck(new Vector2(500, y), 3, true);
        var ally = await CreateDeck(new Vector2(600, y), 5, true);
        var stranger = await CreateDeck(new Vector2(700, y), 5, true);
        var unlaid = await CreateDeck(new Vector2(800, y), 5, true);
        var walls = new Dictionary<EntityUid, EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var crew = ConvoyCrew(deck, "WGCrewDeckhand", "mines", new Vector2(1.5f, 1.5f));
            Server.System<WGCrewEscortSystem>().AddAlly(deck, ally);
            Server.System<WGCrewEscortSystem>().AddAlly(deck, unlaid);
            foreach (var hull in new[] { ally, stranger, unlaid })
            {
                walls[hull] = SEntMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(hull, new Vector2(3.5f, 2.5f)));
                var mine = SEntMan.SpawnAttachedTo(small ? null : "NavalMine90mm", new EntityCoordinates(hull, new Vector2(2.5f, 2.5f)));
                if (hull != unlaid)
                {
                    var firing = SEntMan.EnsureComponent<WGCrewShipFireComponent>(mine);
                    firing.Crew = crew;
                    firing.Launched = true;
                }

                if (small)
                    Server.System<ExplosionSystem>().QueueExplosion(mine, "Default", 5f, 1f, 1f);
                else
                    Server.System<ExplosionSystem>().TriggerExplosive(mine);
                // The blast goes off after the mine is gone.
                SEntMan.DeleteEntity(mine);
            }
        });
        await RunTicks(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Harmed(ally), Is.False, "The mine's blast spares an ally.");
            Assert.That(SEntMan.System<SharedMapSystem>().GetFilledTileCount((ally, SEntMan.GetComponent<MapGridComponent>(ally))), Is.EqualTo(25),
                "And its floor.");
            Assert.That(Harmed(stranger), Is.True, "Nobody else is spared.");
            Assert.That(Harmed(unlaid), Is.True, "A mine no crew laid spares nobody.");
        });

        bool Harmed(EntityUid hull) => !SEntMan.TryGetComponent(walls[hull], out DamageableComponent? damage) || damage.TotalDamage > 0;
    }

    /// <summary>A friend berthed at a ship never silences its guns, whether or not it would be taken along on a jump.</summary>
    [Test]
    public async Task ABerthedFriendDoesNotSilenceTheGuns()
    {
        var (deck, berthed, _, _) = await CreateDockingPair(gravity: true);
        var prey = await CreateDeck(new Vector2(500, 3300), 3, true);
        var gunners = Server.System<WGGunnerDutySystem>();
        var xforms = Server.System<SharedTransformSystem>();
        EntityUid gun = default;
        MapCoordinates At() => xforms.ToMapCoordinates(new EntityCoordinates(prey, new Vector2(1.5f, 1.5f)));
        await Server.WaitAssertion(() =>
        {
            foreach (var ship in new[] { deck, berthed })
            {
                SEntMan.EnsureComponent<ShuttleComponent>(ship);
                SEntMan.EnsureComponent<CompanyComponent>(ship).CompanyName = "WGAshfallReavers";
            }

            var configuration = Server.System<DockingSystem>().GetDockingConfig(deck, berthed);
            Assert.That(configuration, Is.Not.Null);
            Server.System<ShuttleSystem>().FTLDock((deck, SEntMan.GetComponent<TransformComponent>(deck)), configuration!);
            Assert.That(Server.System<DockingSystem>().AreGridsDocked(deck, berthed), Is.True);
#pragma warning disable RA0002
            SEntMan.EnsureComponent<FTLLockComponent>(berthed).Enabled = false;
#pragma warning restore RA0002

            gun = SEntMan.SpawnAttachedTo("WGTestCrewCannon", new EntityCoordinates(deck, new Vector2(1.5f, 1.5f)));
            var from = xforms.GetWorldPosition(gun);
            var middle = Vector2.Transform(SEntMan.GetComponent<MapGridComponent>(berthed).LocalAABB.Center, xforms.GetWorldMatrix(berthed));
            xforms.SetWorldPosition(prey, middle + Vector2.Normalize(middle - from) * 100f);
            Assert.That(gunners.ClearGuns(deck, "berth", new List<EntityUid> { gun }, prey, At()), Is.EquivalentTo(new[] { gun }),
                "A ship berthed alongside can't get out of the way.");
            Server.System<DockingSystem>().UndockDocks(berthed);
        });
        await RunTicks(Ticks(0.6));
        await Server.WaitAssertion(() => Assert.That(gunners.ClearGuns(deck, "berth", new List<EntityUid> { gun }, prey, At()), Is.Empty,
            "Once it has cast off it is spared like any other."));
    }

    /// <summary>
    /// An outsider's call to arms sets a crew on a stranger, but not on a ship of its own faction, whatever crew
    /// profile each flies under, nor on one of its formation.
    /// </summary>
    [Test]
    public async Task ACallToArmsSetsNoCrewOnItsOwnSide()
    {
        var deck = await CreateDeck(new Vector2(500, 3600), 3, true);
        var kin = await CreateDeck(new Vector2(600, 3600), 3, true);
        var partner = await CreateDeck(new Vector2(700, 3600), 3, true);
        var stranger = await CreateDeck(new Vector2(800, 3600), 3, true);
        await Server.WaitAssertion(() =>
        {
            ConvoyCrew(deck, "WGCrewPilot", "call", new Vector2(1.5f));
            SEntMan.EnsureComponent<CompanyComponent>(deck).CompanyName = "TSF";
            SEntMan.EnsureComponent<CompanyComponent>(kin).CompanyName = "TSFCivilian";
            Server.System<WGCrewSetupSystem>().MarkProfile(deck, "WGCrewProfileTsf");
            Server.System<WGCrewSetupSystem>().MarkProfile(kin, "WGCrewProfileHauler");
            Server.System<WGCrewEscortSystem>().AddAlly(deck, partner);

            var alerts = Server.System<WGCrewAlertSystem>();
            alerts.ReportCall(deck, "call", kin);
            alerts.ReportCall(deck, "call", partner);
            Assert.That(alerts.GetHostileShips(deck, "call"), Is.Empty, "Nobody turns on his own at another's word.");
            alerts.ReportCall(deck, "call", stranger);
            Assert.That(alerts.GetHostileShips(deck, "call"), Is.EquivalentTo(new[] { stranger }));
        });
    }

    /// <summary>The caller's own check is put to every ship of the formation that hears the call, not only the one called.</summary>
    [Test]
    public async Task ACallToArmsPassesOverAPartnerTheCallerRulesOut()
    {
        var deck = await CreateDeck(new Vector2(500, 3700), 3, true);
        var partner = await CreateDeck(new Vector2(600, 3700), 3, true);
        var foe = await CreateDeck(new Vector2(700, 3700), 3, true);
        await Server.WaitAssertion(() =>
        {
            ConvoyCrew(deck, "WGCrewPilot", "called", new Vector2(1.5f));
            ConvoyCrew(partner, "WGCrewPilot", "partner", new Vector2(1.5f));
            Server.System<WGCrewEscortSystem>().AddAlly(deck, partner);

            var alerts = Server.System<WGCrewAlertSystem>();
            alerts.ReportCall(deck, "called", foe, (grid, _) => grid != partner);
            Assert.That(alerts.GetHostileShips(deck, "called"), Is.EquivalentTo(new[] { foe }));
            Assert.That(alerts.GetHostileShips(partner, "partner"), Is.Empty, "It is fighting the caller, say.");
            alerts.ReportCall(deck, "called", foe);
            Assert.That(alerts.GetHostileShips(partner, "partner"), Is.EquivalentTo(new[] { foe }));
        });
    }

    /// <summary>A blast asks about things its own damage has already deleted; that answers no and doesn't throw.</summary>
    [Test]
    public async Task SomethingTheBlastDeletedIsNobodysAlly()
    {
        var deck = await CreateDeck(new Vector2(500, 3200), 3, true);
        await Server.WaitAssertion(() =>
        {
            var crew = ConvoyCrew(deck, "WGCrewDeckhand", "gone", new Vector2(0.5f, 0.5f));
            var wall = SEntMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(deck, new Vector2(2.5f, 2.5f)));
            var protection = Server.System<WGCrewFriendlyFireSystem>();
            Assert.That(protection.SparedByBlast(crew, wall), Is.True, "Its own ship is spared.");

            SEntMan.DeleteEntity(wall);
            Assert.That(protection.SparedByBlast(crew, wall), Is.False);
            Assert.That(protection.Protected(crew, wall), Is.False);
        });
    }

    [TestPrototypes]
    private const string BlastPrototypes = @"
- type: entity
  id: WGTestBlastBoarder
  components:
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: ""-0.35,-0.35,0.35,0.35""
        layer:
        - MidImpassable
  - type: Damageable
    damageContainer: StructuralInorganic
  - type: MobState
";

    /// <summary>
    /// A crew's blast on its own ship hurts a boarder who attacked it but not the ship, and one that hits a stranger's
    /// locker spares a crewmate shut inside. Its own locker is spared, but is no cover for a boarder in it.
    /// </summary>
    [Test]
    public async Task ACrewsBlastJudgesEachOfThoseItReaches()
    {
        var deck = await CreateDeck(new Vector2(500, 3800), 5, true);
        var stranger = await CreateDeck(new Vector2(600, 3800), 5, true);
        EntityUid boarder = default, wall = default, locker = default, mate = default;
        EntityUid closet = default, stowaway = default, sleeper = default;
        await Server.WaitAssertion(() =>
        {
            var crew = ConvoyCrew(deck, "WGCrewDeckhand", "blast", new Vector2(0.5f, 0.5f));
            mate = ConvoyCrew(deck, "WGCrewDeckhand", "blast", new Vector2(0.5f, 1.5f));
            boarder = SEntMan.SpawnAttachedTo("WGTestBlastBoarder", new EntityCoordinates(deck, new Vector2(2.5f, 2.5f)));
            wall = SEntMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(deck, new Vector2(3.5f, 2.5f)));
            locker = SEntMan.SpawnAttachedTo("ClosetMaintenance", new EntityCoordinates(stranger, new Vector2(2.5f, 2.5f)));
            Assert.That(Server.System<EntityStorageSystem>().Insert(mate, locker), Is.True);
            Server.System<MobAggroSystem>().Grudge(crew, boarder, null);
            closet = SEntMan.SpawnAttachedTo("ClosetMaintenance", new EntityCoordinates(deck, new Vector2(2.5f, 1.5f)));
            stowaway = SEntMan.SpawnAttachedTo("WGTestBlastBoarder", new EntityCoordinates(deck, new Vector2(2.5f, 1.5f)));
            sleeper = ConvoyCrew(deck, "WGCrewDeckhand", "blast", new Vector2(2.5f, 1.5f));
            Assert.That(Server.System<EntityStorageSystem>().Insert(stowaway, closet), Is.True);
            Assert.That(Server.System<EntityStorageSystem>().Insert(sleeper, closet), Is.True);
            Server.System<MobAggroSystem>().Grudge(crew, stowaway, null);

            foreach (var hull in new[] { deck, stranger })
            {
                var mine = SEntMan.SpawnAttachedTo(null, new EntityCoordinates(hull, new Vector2(2.5f, 2.5f)));
                var firing = SEntMan.EnsureComponent<WGCrewShipFireComponent>(mine);
                firing.Crew = crew;
                firing.Launched = true;
                Server.System<ExplosionSystem>().QueueExplosion(mine, "Default", 5f, 1f, 1f);
                SEntMan.DeleteEntity(mine);
            }
        });
        await RunTicks(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Pierced(boarder), Is.True, "Its own hull is no cover for a boarder.");
            Assert.That(Pierced(wall), Is.False);
            Assert.That(SEntMan.System<SharedMapSystem>().GetFilledTileCount((deck, SEntMan.GetComponent<MapGridComponent>(deck))), Is.EqualTo(25));
            Assert.That(Pierced(locker), Is.True, "The locker is a stranger's.");
            Assert.That(Pierced(mate), Is.False, "The man in it is not.");
            Assert.That(Pierced(stowaway), Is.True, "The crew's own locker does not hide a boarder.");
            Assert.That(Pierced(closet), Is.False);
            Assert.That(Pierced(sleeper), Is.False);
        });

        // Piercing, as nothing but the blast deals it here.
        bool Pierced(EntityUid uid) => !SEntMan.TryGetComponent(uid, out DamageableComponent? damage)
                                       || damage.Damage.DamageDict.TryGetValue("Piercing", out var amount) && amount > 0;
    }
}
