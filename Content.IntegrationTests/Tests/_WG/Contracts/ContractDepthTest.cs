#nullable enable
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Server._WG.Contracts;
using Content.Server._WG.RoundSetup;
using Content.Shared._WG.Contracts;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Mind;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>Bonuses, rival sales, twists and sighting-based searches.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractDepthTest
{
    /// <summary>The id of the crew the test puts in the round setup, clear of any a real lobby gets.</summary>
    private const int CrewId = 90413;

    private const string Courier = "WGTestDepthCourier";
    private const string Ambush = "WGTestDepthAmbush";
    private const string Search = "WGTestDepthSearch";
    private const string Staged = "WGTestDepthStaged";
    private const string SameArea = "WGTestDepthSameArea";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: wgContract
  id: {Courier}
  contractor: WGContractorHalcyon
  category: Delivery
  tier: 2
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 1000, 1000
  minutes: 40
  weight: 0
  bonuses:
  - !type:WGContractBonusFast {{}}
  - !type:WGContractBonusNoDeaths {{}}
  - !type:WGContractBonusIntact
    pay: 0.15
  rival:
    contractor: WGContractorCamelot
  objective: !type:WGContractCourier
    package: WGContractParcelFragile
    from: Board
    to: Contractor

- type: wgContract
  id: {Ambush}
  contractor: WGContractorHalcyon
  category: Delivery
  tier: 2
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 1000, 1000
  minutes: 40
  weight: 0
  twists:
  - !type:WGContractTwistAmbush
    message: wg-contract-twist-ambush-dropoff
    encounter: WGContractTargetRaiderPair
    at: Destination
    chance: 1
  objective: !type:WGContractCourier
    package: WGContractParcel
    from: Board
    to: Contractor

- type: wgContract
  id: {Search}
  contractor: WGContractorCaelMarshals
  category: Bounty
  tier: 4
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 1000, 1000
  minutes: 60
  weight: 0
  clues: {{}}
  objective: !type:WGContractBounty
    encounters: [ WGContractTargetSkip ]
    minDistance: 3000
    maxDistance: 4500

- type: wgContract
  id: {Staged}
  contractor: WGContractorHalcyon
  category: Delivery
  tier: 2
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 1000, 1000
  minutes: 60
  weight: 0
  objective: !type:WGContractStages
    stages:
    - name: wg-contract-cael-errand-spares
      pay: 0.4
      objective: !type:WGContractCourier
        package: WGContractParcel
        from: Board
        to: Contractor
    - name: wg-contract-cael-errand-spares
      objective: !type:WGContractCourier
        package: WGContractParcel
        from: Board
        to: Other
        destinations: [ WGContractorCamelot ]

- type: wgContract
  id: {SameArea}
  contractor: WGContractorHalcyon
  category: Bounty
  tier: 2
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 1000, 1000
  minutes: 60
  weight: 0
  objective: !type:WGContractStages
    stages:
    - name: wg-contract-cael-errand-spares
      pay: 0.4
      objective: !type:WGContractSweep
        points: 1, 1
        minDistance: 3000
        maxDistance: 5000
    - name: wg-contract-cael-errand-spares
      sameArea: true
      objective: !type:WGContractPicket
        encounters: [ WGContractTargetClaimJumper ]
        minDistance: 3000
        maxDistance: 5000
        stationClearance: 500
        latticeClearance: 0
";

    [Test]
    public async Task ContractsHaveDepth()
    {
        // Dirty: the test builds stations and ships the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var xforms = entMan.System<SharedTransformSystem>();

        EntityUid central = default, halcyon = default, camelot = default, board = default, mob = default;
        WGContractHolder holder = default;
        await server.WaitAssertion(() =>
        {
            central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            halcyon = ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "TSFMCHalcyon");
            camelot = ContractFlowTest.Station(server, map, new Vector2(-4000f, 0f), "USSPCamelot");
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Depth");
            minds.TransferTo(mind.Owner, mob);
            holder = contracts.HolderOf(mob)!.Value;
        });

        // Bonuses and a rival buyer: the offer lists both; damaged cargo loses its bonus; sold to the rival, the rest are met.
        WGContract courier = default!;
        EntityUid parcel = default;
        await server.WaitAssertion(() =>
        {
            courier = contracts.PostOffer(Courier)!;
            Assert.That(courier, Is.Not.Null);
            var offered = contracts.View(courier);
            Assert.That(offered.Bonuses.Select(b => b.State), Is.All.EqualTo(WGContractBonusState.Open));
            Assert.That(offered.Bonuses, Has.Count.EqualTo(3));
            Assert.That(offered.Rival, Is.Not.Null.And.Not.Empty, "The offer did not say who else would buy its cargo.");

            Assert.That(contracts.ForceAccept(mob, courier.Id, board), Is.True);
            Assert.That(courier.RivalStation, Is.EqualTo(camelot), "The rival buyer's station was not found.");
            parcel = courier.Items.Single();
            var damage = entMan.System<DamageableSystem>();
            damage.TryChangeDamage(parcel, new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 5));
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(courier.CargoDamaged, Is.True, "Damaged cargo did not lose its undamaged bonus.");
            Assert.That(contracts.View(courier).Bonuses[2].State, Is.EqualTo(WGContractBonusState.Lost));
            entMan.System<SharedContainerSystem>().TryRemoveFromContainer(parcel);
            xforms.SetCoordinates(parcel, new EntityCoordinates(ContractFlowTest.Largest(server, camelot), 1.5f, 1.5f));
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(courier.Status, Is.EqualTo(WGContractStatus.Completed), "Cargo taken to the rival's station did not sell.");
            Assert.That(courier.SoldToRival, Is.True);
            Assert.That(courier.PayFactor, Is.EqualTo(1.3f).Within(0.001f), "The rival did not pay its price.");
            Assert.That(courier.BonusesMet, Is.EquivalentTo(new[] { 0, 1 }), "The fast and no-deaths bonuses were not met.");
            // Tier 2 earns 100, and each of the two bonuses met adds a tenth of it.
            Assert.That(contracts.Standing(holder, "WGContractorCamelot"), Is.EqualTo(120), "The rival gained no standing.");
            Assert.That(contracts.Standing(holder, "WGContractorHalcyon"), Is.EqualTo(-200), "The client did not hold the sale against the crew.");
            Assert.That(contracts.View(courier).Bonuses.Select(b => b.State),
                Is.EqualTo(new[] { WGContractBonusState.Met, WGContractBonusState.Met, WGContractBonusState.Lost }));
        });

        // A complication: ships wait at the drop-off, and come in once the crew is close; they withdraw when it ends.
        WGContract ambush = default!;
        await server.WaitAssertion(() =>
        {
            ambush = contracts.PostOffer(Ambush)!;
            Assert.That(contracts.View(ambush).Twist, Is.True, "The offer did not say a complication may happen.");
            Assert.That(contracts.ForceAccept(mob, ambush.Id, board), Is.True);
            Assert.That(ambush.Twist, Is.EqualTo(0), "A sure complication was not rolled.");
            Assert.That(ambush.TwistFired, Is.False, "The complication fired before the crew came near.");
            // Aboard the drop-off the ambush waits: it would be sent against the station.
            xforms.SetCoordinates(mob, new EntityCoordinates(ContractFlowTest.Largest(server, halcyon), 2.5f, 2.5f));
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(ambush.TwistFired, Is.False, "The ambush was sprung by crew already aboard the drop-off.");
            // Out in space near it, as a ship coming in, it springs.
            var halcyonAt = xforms.GetMapCoordinates(ContractFlowTest.Largest(server, halcyon));
            xforms.SetMapCoordinates(mob, new MapCoordinates(halcyonAt.Position + new Vector2(0f, 400f), halcyonAt.MapId));
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(ambush.TwistFired, Is.True, "Coming near the drop-off did not spring the ambush.");
            Assert.That(ambush.TwistEncounter, Is.Not.Null, "The ambush sent no ships.");
            Assert.That(contracts.View(ambush).TwistNote, Is.Not.Null, "The page did not say the complication happened.");
            Assert.That(contracts.TryAbandon(holder, ambush.Id), Is.True);
            Assert.That(ambush.TwistEncounter, Is.Null, "The ambush was not withdrawn when the contract ended.");
            xforms.SetCoordinates(mob, new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));

            // No complications back to back: after one fires, the crew's next three contracts roll none, however sure.
            for (var i = 0; i < 4; i++)
            {
                var next = contracts.PostOffer(Ambush)!;
                Assert.That(contracts.ForceAccept(mob, next.Id, board), Is.True);
                Assert.That(next.Twist, i < 3 ? Is.Null : Is.EqualTo(0), $"Contract {i + 1} after a complication rolled the wrong way.");
                Assert.That(contracts.TryAbandon(holder, next.Id), Is.True);
            }

            // The rest is the crew's: a member with no rest of their own, such as one who joined after, signs into it and counts it down.
            var setup = entMan.System<WGRoundSetupSystem>();
            var lobbies = (IDictionary) typeof(WGRoundSetupSystem).GetField("_lobbies", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(setup)!;
            var rests = (Dictionary<NetUserId, int>) typeof(WGContractSystem).GetField("_twistRest", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(contracts)!;
            var veteran = new NetUserId(Guid.NewGuid());
            lobbies[CrewId] = Crew(holder.User, veteran);
            rests[veteran] = 3;
            try
            {
                var joined = contracts.PostOffer(Ambush)!;
                Assert.That(contracts.ForceAccept(mob, joined.Id, board), Is.True);
                Assert.That(joined.Twist, Is.Null, "A crewmate with no rest of their own rolled a complication during the crew's rest.");
                Assert.That(rests.GetValueOrDefault(veteran), Is.EqualTo(2), "A crewmate's contract did not count down the crew's rest.");
                Assert.That(contracts.TryAbandon(holder, joined.Id), Is.True);
            }
            finally
            {
                lobbies.Remove(CrewId);
                rests.Clear();
            }
        });

        // Clues: a search circle instead of a waypoint, narrowed by each sighting until the target is pinned down.
        WGContract search = default!;
        await server.WaitAssertion(() =>
        {
            search = contracts.PostOffer(Search)!;
            Assert.That(contracts.View(search).Clues, Is.Not.Null, "The offer did not say it is a search.");
            Assert.That(contracts.ForceAccept(mob, search.Id, board), Is.True);
            Assert.That(search.ClueCentre, Is.Not.Null, "The search did not start.");
            var view = contracts.View(search);
            Assert.That(view.Coordinates, Is.Null, "A target still being searched for gave its coordinates.");
            Assert.That(view.Map?.Radius, Is.EqualTo(6000f), "The page did not show the search circle.");
            search.NextClue = TimeSpan.Zero;
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(search.ClueRadius, Is.EqualTo(3000f).Within(1f), "A sighting did not narrow the search.");
            Assert.That(search.ClueCentre, Is.Not.Null);
            search.ClueRadius = 1000f;
            search.NextClue = TimeSpan.Zero;
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(search.ClueCentre, Is.Null, "A search narrowed below its last circle did not pin the target down.");
            Assert.That(contracts.View(search).Coordinates, Is.Not.Null, "The pinned target gave no coordinates.");
        });

        // Stages: the first stage's delivery pays its share and starts the second; the second's finishes the contract.
        WGContract staged = default!;
        var owedBefore = 0;
        var standingBefore = 0;
        EntityUid first = default;
        await server.WaitAssertion(() =>
        {
            staged = contracts.PostOffer(Staged)!;
            Assert.That(contracts.View(staged).Stages.Select(s => s.Percent), Is.EqualTo(new[] { 40, 60 }), "The stages' shares were not shown.");
            Assert.That(contracts.ForceAccept(mob, staged.Id, board), Is.True);
            Assert.That(staged.Destination, Is.EqualTo(halcyon), "The first stage does not go to the client.");
            owedBefore = contracts.Owed(holder);
            standingBefore = contracts.Standing(holder, "WGContractorHalcyon");
            first = staged.Items.Single();
            entMan.System<SharedContainerSystem>().TryRemoveFromContainer(first);
            xforms.SetCoordinates(first, new EntityCoordinates(ContractFlowTest.Largest(server, halcyon), 1.5f, 1.5f));
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(staged.Status, Is.EqualTo(WGContractStatus.Active), "Finishing the first stage ended the contract.");
            Assert.That(staged.Stage, Is.EqualTo(1), "The contract did not move on to its second stage.");
            Assert.That(staged.Destination, Is.EqualTo(camelot), "The second stage does not go where it says.");
            Assert.That(contracts.Owed(holder), Is.EqualTo(owedBefore + 400), "The first stage did not pay its share.");
            Assert.That(contracts.Standing(holder, "WGContractorHalcyon"), Is.EqualTo(standingBefore), "Standing moved before the last stage.");
            var second = staged.Items.Single();
            Assert.That(second, Is.Not.EqualTo(first), "The second stage has no cargo of its own.");
            entMan.System<SharedContainerSystem>().TryRemoveFromContainer(second);
            xforms.SetCoordinates(second, new EntityCoordinates(ContractFlowTest.Largest(server, camelot), 1.5f, 1.5f));
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(staged.Status, Is.EqualTo(WGContractStatus.Completed), "Finishing the last stage did not complete it.");
            // A newcomer's first finished contract this shift adds its bonus to its last payment, if this is it.
            Assert.That(contracts.Owed(holder), Is.EqualTo(owedBefore + 1000).Or.EqualTo(owedBefore + 1000 + (int) System.MathF.Round(600 * server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").NewcomerPay)),
                "The stages together did not pay the whole reward.");
            Assert.That(contracts.Standing(holder, "WGContractorHalcyon"), Is.EqualTo(standingBefore + 100));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A stage with sameArea is worked in the circle the stage before it was, not in one rolled afresh.</summary>
    [Test]
    public async Task StageCanKeepTheAreaBeforeIt()
    {
        // Dirty: the test builds stations the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var xforms = entMan.System<SharedTransformSystem>();

        EntityUid board = default, mob = default;
        WGContract staged = default!;
        MapCoordinates swept = default, posted = default;
        await server.WaitAssertion(() =>
        {
            var central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "TSFMCHalcyon");
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Test Same Area").Owner, mob);

            staged = contracts.PostOffer(SameArea)!;
            Assert.That(staged, Is.Not.Null);
            Assert.That(contracts.ForceAccept(mob, staged.Id, board), Is.True);
            Assert.That(staged.Points, Has.Count.EqualTo(1), "The sweep stage has no point.");
            Assert.That(staged.Area, Is.Not.Null, "The sweep stage posted no area.");
            posted = staged.Area!.Value;
            swept = staged.Points[0];
            xforms.SetCoordinates(mob, new EntityCoordinates(map.MapUid, swept.Position));
        });
        await pair.RunTicksSync(120);
        await server.WaitAssertion(() =>
        {
            Assert.That(staged.Stage, Is.EqualTo(1), "Logging the sweep's point did not start the picket.");
            Assert.That(staged.Area, Is.Not.Null, "The picket stage has no area.");
            Assert.That((staged.Area!.Value.Position - posted.Position).Length(), Is.LessThanOrEqualTo(1f),
                "The picket was given a fresh area instead of the sweep's.");
            Assert.That(staged.Site, Is.Not.Null, "The picket has no point to hold.");
            Assert.That((staged.Site!.Value.Position - staged.Area.Value.Position).Length(), Is.LessThanOrEqualTo(staged.AreaRadius + 1f),
                "The point to hold is outside the kept area.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A started crew of the given players, none of them spawned as its members.</summary>
    private static object Crew(params NetUserId[] users)
    {
        var lobbyType = typeof(WGRoundSetupSystem).GetNestedType("Lobby", BindingFlags.NonPublic)!;
        var memberType = typeof(WGRoundSetupSystem).GetNestedType("Member", BindingFlags.NonPublic)!;
        var lobby = Activator.CreateInstance(lobbyType, nonPublic: true)!;
        lobbyType.GetField("Id")!.SetValue(lobby, CrewId);
        lobbyType.GetField("Started")!.SetValue(lobby, true);
        var roster = (IDictionary) lobbyType.GetField("Members")!.GetValue(lobby)!;
        foreach (var user in users)
        {
            roster[user] = Activator.CreateInstance(memberType, nonPublic: true)!;
        }

        return lobby;
    }
}
