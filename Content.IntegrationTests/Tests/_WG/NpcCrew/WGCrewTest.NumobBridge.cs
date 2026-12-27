#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._WG.NpcCrew;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    // An anchored entity numob's default hazard set matches, with no body to block a path.
    [TestPrototypes]
    private const string NumobBridgePrototypes = @"
- type: entity
  id: WGTestCrewHazard
  components:
  - type: Transform
    anchored: true
  - type: DamageContacts
    damage:
      types:
        Heat: 1
";

    /// <summary>A crewman's numob allies are those his guns spare: a welcome visitor of another faction, not a hostile.</summary>
    [Test]
    public async Task CrewNumobAlliesAreWhomTheirGunsSpare()
    {
        var deck = await CreateDeck(new Vector2(360, -40), 7, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var hand = ConvoyCrew(deck, "WGCrewDeckhand", "allies", new Vector2(1.5f));
            var visitor = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(3.5f, 1.5f)));
            var stranger = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(5.5f, 1.5f)));
            SEntMan.EnsureComponent<CompanyComponent>(hand).CompanyName = "MMC";
            SEntMan.EnsureComponent<CompanyComponent>(visitor).CompanyName = "MMC";
            Assert.That(Server.System<NpcFactionSystem>().IsEntityFriendly(hand, visitor), Is.False,
                "Precondition: the visitor's faction is not the crew's friend.");

            var numob = Server.System<NumobSystem>();
            Assert.That(numob.IsAlly(hand, visitor), Is.True, "numob takes a welcome visitor for the crewman's enemy");
            Assert.That(numob.IsAlly(hand, stranger), Is.False, "numob takes a hostile stranger for the crewman's ally");
        });
    }

    /// <summary>
    /// A crewman's numob group is his crew on his post, so a crewman and a mob of his faction on the same deck are in
    /// different groups and squads.
    /// </summary>
    [Test]
    public async Task CrewNumobGroupIsTheirCrew()
    {
        var deck = await CreateDeck(new Vector2(380, -40), 7, gravity: true);
        EntityUid hand = default, merc = default;
        await Server.WaitAssertion(() =>
        {
            hand = ConvoyCrew(deck, "WGCrewDeckhand", "squad", new Vector2(1.5f));
            merc = SEntMan.SpawnAtPosition("MobMercenarySoldierPistol", new EntityCoordinates(deck, new Vector2(2.5f, 1.5f)));
            var factions = Server.System<NpcFactionSystem>();
            factions.ClearFactions(merc);
            foreach (var faction in SEntMan.GetComponent<NpcFactionMemberComponent>(hand).Factions)
            {
                factions.AddFaction(merc, faction.Id);
            }

            SEntMan.EnsureComponent<NumobComponent>(merc);

            // Applying the crew re-keys him at once, not at the registry's next refresh.
            var groups = Server.System<MobGroupSystem>();
            Assert.That(groups.TryGetKey(hand, out var spawnKey), Is.True, "the crewman is in no group");
            Assert.That(spawnKey.Name, Is.EqualTo(WGCrewNumobSystem.GroupPrefix + "squad"), "the spawned crewman's group is not his crew yet");
        });

        await RunTicks(Ticks(2.5f));
        await Server.WaitAssertion(() =>
        {
            var groups = Server.System<MobGroupSystem>();
            Assert.That(groups.TryGetKey(hand, out var crewKey), Is.True, "the crewman is in no group");
            Assert.That(crewKey.Name, Is.EqualTo(WGCrewNumobSystem.GroupPrefix + "squad"), "the crewman's group is not his crew");
            Assert.That(crewKey.Grid, Is.EqualTo(deck), "the crewman's group is not on his post");
            Assert.That(groups.TryGetKey(merc, out var mercKey), Is.True);
            Assert.That(mercKey, Is.Not.EqualTo(crewKey), "a mob of the crew's faction shares the crew's group");
        });

        await RunTicks(Ticks(1.5f));
        await Server.WaitAssertion(() =>
        {
            var squads = Server.System<MobSquadSystem>();
            Assert.That(squads.TryGetGroup(hand, out var squad), Is.True, "the crewman joined no squad");
            Assert.That(squad!.Members, Does.Not.Contain(merc), "a mob of the crew's faction joined the crew's squad");
        });
    }

    /// <summary>A report that came with a place (<see cref="MobSensesSystem.Report"/>) is known there, not where the hostile stands now.</summary>
    [Test]
    public async Task CrewRecallRadioSightingWherePlaced()
    {
        var deck = await CreateDeck(new Vector2(400, -40), 11, gravity: true);
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            var hand = ConvoyCrew(deck, "WGCrewDeckhand", "radio", new Vector2(1.5f));
            var hostile = Closet(deck);
            var place = new EntityCoordinates(deck, new Vector2(7.5f, 7.5f));
            var now = Server.ResolveDependency<IGameTiming>().CurTime;
            var numob = Server.System<NumobSystem>();
            var xforms = Server.System<SharedTransformSystem>();
            Server.System<MobSensesSystem>().Report(hand, hostile, numob.Anchor(xforms.ToMapCoordinates(place)),
                now - TimeSpan.FromSeconds(1), now + TimeSpan.FromSeconds(30));

            var senses = SEntMan.GetComponent<MobSensesComponent>(hand);
            Server.System<MobSensesSystem>().Refresh(hand, senses);
            AssertKnownAt(senses, hostile, place);
        });
    }

    /// <summary>A hostile one crewman saw is known to a crewmate where the squad last saw it.</summary>
    [Test]
    public async Task CrewRecallSharedSightingWhereSeen()
    {
        var deck = await CreateDeck(new Vector2(420, -40), 11, gravity: true);
        const string group = "shared";
        EntityUid spotter = default, mate = default, hostile = default;
        await Server.WaitPost(() =>
        {
            FillCrewTestAir(deck);
            spotter = SleepingCrewman(deck, group, new Vector2(1.5f, 1.5f));
            mate = SleepingCrewman(deck, group, new Vector2(3.5f, 1.5f));
            hostile = Closet(deck);
        });

        await RunTicks(Ticks(1.5f));
        await Server.WaitAssertion(() =>
        {
            var place = new EntityCoordinates(deck, new Vector2(7.5f, 7.5f));
            var numob = Server.System<NumobSystem>();
            Assert.That(Server.System<MobSquadSystem>().TryGetGroup(spotter, out var squad), Is.True, "Precondition: the crew is a squad.");
            squad!.Known[hostile] = new MobSquadHostile
            {
                Position = numob.Anchor(Server.System<SharedTransformSystem>().ToMapCoordinates(place)),
                // Older than his intuition, so he knows it where it was seen rather than where it stands now.
                SeenAt = Server.ResolveDependency<IGameTiming>().CurTime
                    - SEntMan.GetComponent<MobSensesComponent>(mate).Intuition - TimeSpan.FromSeconds(1),
            };

            // The mate was struck by it, so his crew's rules let him go after it unseen.
            var now = Server.ResolveDependency<IGameTiming>().CurTime;
            Server.System<MobAggroSystem>().Grudge(mate, hostile, now + TimeSpan.FromSeconds(10));

            var senses = SEntMan.GetComponent<MobSensesComponent>(mate);
            Server.System<MobSensesSystem>().Refresh(mate, senses);
            AssertKnownAt(senses, hostile, place);
        });
    }

    /// <summary>A crewman on a hazard plans his escape off it, as any numob mob does.</summary>
    [Test]
    public async Task CrewEscapeHazards()
    {
        var deck = await CreateDeck(new Vector2(440, -40), 9, gravity: true);
        EntityUid hand = default;
        await StayAwake(async () =>
        {
            await Server.WaitPost(() =>
            {
                FillCrewTestAir(deck);
                SEntMan.SpawnAtPosition("WGTestCrewHazard", new EntityCoordinates(deck, new Vector2(4.5f, 4.5f)));
            });

            await RunTicks(Ticks(1f));
            await Server.WaitAssertion(() =>
            {
                hand = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
                    new EntityCoordinates(deck, new Vector2(4.5f, 4.5f)), "hazard")!.Value;
                Assert.That(Server.System<MobHazardSystem>().InHazard(hand), Is.True, "the crewman doesn't know he stands on a hazard");
            });

            await WaitUntil(() => SEntMan.GetComponent<NumobComponent>(hand).Counts.GetValueOrDefault(nameof(MobDecisionKind.Escape)) > 0,
                300, () => $"the crewman never planned an escape: {Describe(hand)}");
            await WaitUntil(() => !Server.System<MobHazardSystem>().InHazard(hand), 300,
                () => $"the crewman stayed on the hazard: {Describe(hand)} counts={string.Join(" ", SEntMan.GetComponent<NumobComponent>(hand).Counts.Select(c => $"{c.Key}={c.Value}"))}");
            await Server.WaitPost(() => SEntMan.GetComponent<HTNComponent>(hand).Enabled = false);
        });
    }

    /// <summary>A hostile in a closet in the deck's far corner, out of sight of the rest of the deck.</summary>
    private EntityUid Closet(EntityUid deck)
    {
        for (var x = 6; x <= 10; x++)
        {
            for (var y = 6; y <= 10; y++)
            {
                if (x is 6 or 10 || y is 6 or 10)
                    SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(x + 0.5f, y + 0.5f)));
            }
        }

        return SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(8.5f, 8.5f)));
    }

    /// <summary>A crewman whose planning stays on, as alert sharing needs, but asleep so only the test senses for him.</summary>
    private EntityUid SleepingCrewman(EntityUid deck, string group, Vector2 at)
    {
        var uid = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand, new EntityCoordinates(deck, at), group)!.Value;
        var htn = SEntMan.GetComponent<HTNComponent>(uid);
        htn.SleepPlayerCheckRangeOverride = 0f;
        SEntMan.GetComponent<WGCrewComponent>(uid).KeepActive = false;
        Server.System<NPCSystem>().SleepNPC(uid, htn);
        return uid;
    }

    private void AssertKnownAt(MobSensesComponent senses, EntityUid hostile, EntityCoordinates place)
    {
        var xforms = Server.System<SharedTransformSystem>();
        var entry = senses.Known.Find(known => known.Uid == hostile);
        Assert.That(entry, Is.Not.Null, "the crewman does not know of the hostile");
        var at = xforms.ToMapCoordinates(entry!.Position).Position;
        Assert.That((at - xforms.ToMapCoordinates(place).Position).Length(), Is.LessThan(0.01f),
            "the hostile is not known where it was reported");
        Assert.That((at - xforms.GetMapCoordinates(hostile).Position).Length(), Is.GreaterThan(0.5f),
            "the hostile is known where it stands, not where it was reported");
    }
}
