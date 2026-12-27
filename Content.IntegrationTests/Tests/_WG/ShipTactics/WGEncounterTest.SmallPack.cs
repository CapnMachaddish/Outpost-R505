#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.ShipTactics;
using Content.Server._Mono.FireControl;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.NpcCrew;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Encounters;

/// <summary>One ship on its own spaces its runs out, falls back when it is hurt and drops a play that is costing it.</summary>
public sealed partial class WGEncounterTest
{
    private static ProtoId<WGEncounterPrototype> WGTestLoneProto => "WGTestLone";

    [TestPrototypes]
    private const string SmallPackPrototypes = @"
- type: mobTrait
  id: WGTestDoctrineLone
  layer: Ability
  components:
  - type: WGShipDoctrine
    plays: { Slash: 1, Encircle: 1 }
    runGapMin: 10
    runGapMax: 10
    rethinkMin: 1000
    rethinkMax: 1000
    withdrawHull: 0
    tempers: { Steady: 1 }

- type: wgEncounter
  id: WGTestLone
  name: wg-encounter-name-convoy
  start: Manual
  ships:
  - key: one
    vessel: WGDredger
    side: raiders
    skill: Regular
    playerTargetsOnly: true
    traits: [ WGTestDoctrineLone ]
";

    /// <summary>Alone on a target, it spaces its runs, falls back when its shield goes down and drops the play that cost it.</summary>
    [Test]
    public async Task ALoneShipDoesNotSpendItselfOnOnePlay()
    {
        EntityUid encounter = default, prey = default;
        var tactics = Server.System<WGShipTacticsSystem>();
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index(WGTestLoneProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-37000, -37000), MapData.MapId), out encounter), Is.True);
            prey = SpawnPrey(new Vector2(-37000, -36200));
        });

        await RunTicks(120);
        await Server.WaitAssertion(() => Assert.That(Server.System<WGEncounterSystem>().SetOrders(encounter, "one", Attack(prey)), Is.True));
        var one = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["one"].Grid;
        await WaitUntilServer(() => tactics.PackOf(one).Count == 1, 1500);
        await Server.WaitAssertion(() =>
        {
            // The packs are stepped by hand from here, all within one tick.
            var now = Server.ResolveDependency<IGameTiming>().CurTime;
            // The Dredger has no shield of its own, so one is put where its gunnery console stands.
            var mount = SEntMan.SpawnAttachedTo(null, new EntityCoordinates(one, new Vector2(1.5f, -2.5f)));
            var shield = SEntMan.AddComponent<ShipShieldEmitterComponent>(mount);
            Assert.That(SEntMan.GetComponent<TransformComponent>(mount).GridUid, Is.EqualTo(one));

            void Shield(bool down) => shield.Recharging = down;
            void Step(int seconds)
            {
                for (var i = 0; i < seconds; i++)
                    tactics.Plan(now += TimeSpan.FromSeconds(1));
            }

            Shield(false);
            Assert.That(tactics.ForcePlay(one, WGTacticPlay.Slash), Is.True);
            var running = 0;
            for (var i = 0; i < 200; i++)
            {
                Step(1);
                if (tactics.StanceOf(one) == WGTacticStance.Run)
                    running++;
            }

            Assert.That(running, Is.InRange(20, 100), "It makes passes, but spends at least half its time out of the target's guns.");

            for (var i = 0; i < 60 && tactics.StanceOf(one) != WGTacticStance.Run; i++)
                Step(1);
            Assert.That(tactics.StanceOf(one), Is.EqualTo(WGTacticStance.Run));
            Shield(true);
            Step(1);
            Assert.That(tactics.StanceOf(one), Is.EqualTo(WGTacticStance.Withdraw), "Its shield went down on the way in: it breaks off and falls back, alone or not.");
            Step(30);
            Assert.That(tactics.StanceOf(one), Is.EqualTo(WGTacticStance.Withdraw), "It stays back while its shield is down.");
            Step(20);
            Assert.That(tactics.StanceOf(one), Is.Not.EqualTo(WGTacticStance.Withdraw), "But not for ever.");
            Shield(false);

            // Given its own choice again it picks a play for good, and leaves it only because it is losing by it.
            tactics.ForcePlay(one, null);
            foreach (var play in new[] { WGTacticPlay.Encircle, WGTacticPlay.Slash })
            {
                tactics.ForcePlay(one, play);
                Step(1);
                tactics.ForcePlay(one, null);
            }

            Step(20);
            var flown = tactics.PlayOf(one);
            Step(20);
            Assert.That(tactics.PlayOf(one), Is.EqualTo(flown));
            Shield(true);
            Step(1);
            var other = tactics.PlayOf(one);
            Assert.That(other, Is.Not.EqualTo(flown), "A play that costs it its shield is dropped for the other.");
            Shield(false);
            tactics.ForcePlay(one, null);
            Step(1);
            Assert.That(tactics.PlayOf(one), Is.EqualTo(other), "Thinking again, it does not leave a sound play for the one that just failed.");
            Server.System<WGEncounterSystem>().End(encounter);
            SEntMan.DeleteEntity(prey);
        });
        await RunTicks(10);
    }

    /// <summary>Outgunned, a lone ship keeps its distance, but not once that is costing it more than its doctrine bears.</summary>
    [Test]
    public async Task AnOutgunnedShipGivesUpKitingThatFails()
    {
        EntityUid encounter = default, prey = default;
        var tactics = Server.System<WGShipTacticsSystem>();
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index(WGTestLoneProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-33000, -37000), MapData.MapId), out encounter), Is.True);
            prey = SpawnPrey(new Vector2(-33000, -36200));
            // Far more guns than the ship has; they only have to be counted.
            for (var i = 0; i < 60; i++)
                SEntMan.AddComponent<FireControllableComponent>(SEntMan.SpawnAttachedTo(null, new EntityCoordinates(prey, new Vector2(0.5f, 0.5f))));
        });

        await RunTicks(120);
        await Server.WaitAssertion(() => Assert.That(Server.System<WGEncounterSystem>().SetOrders(encounter, "one", Attack(prey)), Is.True));
        var one = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["one"].Grid;
        await WaitUntilServer(() => tactics.PlayOf(one) == WGTacticPlay.Kite, 1500);
        await Server.WaitAssertion(() =>
        {
            var now = Server.ResolveDependency<IGameTiming>().CurTime;
            var mount = SEntMan.SpawnAttachedTo(null, new EntityCoordinates(one, new Vector2(1.5f, -2.5f)));
            var shield = SEntMan.AddComponent<ShipShieldEmitterComponent>(mount);
            void Step(int seconds)
            {
                for (var i = 0; i < seconds; i++)
                    tactics.Plan(now += TimeSpan.FromSeconds(1));
            }

            shield.Recharging = false;
            Step(20);
            Assert.That(tactics.PlayOf(one), Is.EqualTo(WGTacticPlay.Kite), "Outgunned, it keeps its distance.");
            shield.Recharging = true;
            Step(1);
            Assert.That(tactics.PlayOf(one), Is.Not.EqualTo(WGTacticPlay.Kite), "That cost it its shield, so it flies another play.");
            shield.Recharging = false;
            Step(20);
            Assert.That(tactics.PlayOf(one), Is.Not.EqualTo(WGTacticPlay.Kite), "It does not go straight back.");
            Step(120);
            Assert.That(tactics.PlayOf(one), Is.EqualTo(WGTacticPlay.Kite), "Rested, it is tried again.");
            Server.System<WGEncounterSystem>().End(encounter);
            SEntMan.DeleteEntity(prey);
        });
        await RunTicks(10);
    }

    /// <summary>With no attack order, a lone ship answers whoever fires on it and turns from a far attacker to one much nearer.</summary>
    [Test]
    public async Task ALoneShipTurnsOnTheNearerOfItsAttackers()
    {
        EntityUid encounter = default, prey = default, near = default;
        var tactics = Server.System<WGShipTacticsSystem>();
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index(WGTestLoneProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-35000, -37000), MapData.MapId), out encounter), Is.True);
            prey = SpawnPrey(new Vector2(-35000, -36100));
        });

        await RunTicks(120);
        var one = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["one"].Grid;
        await Server.WaitAssertion(() =>
        {
            Server.System<WGEncounterSystem>().SetOrders(encounter, "one", new List<WGCrewObjective> { new() { Kind = WGCrewObjectiveKind.Hold } });
            var at = Server.System<SharedTransformSystem>().GetWorldPosition(one);
            Server.System<SharedTransformSystem>().SetWorldPosition(prey, at + new Vector2(0f, 900f));
            near = SpawnPrey(at + new Vector2(-300f, 0f));
            var hit = new WGCrewHullHitEvent(one, prey);
            SEntMan.EventBus.RaiseLocalEvent(one, ref hit, true);
        });
        await WaitUntilServer(() => tactics.FocusOf(one) == prey, 600);
        await Server.WaitAssertion(() =>
        {
            var hit = new WGCrewHullHitEvent(one, near);
            SEntMan.EventBus.RaiseLocalEvent(one, ref hit, true);
        });
        await WaitUntilServer(() => tactics.FocusOf(one) == near
            && SEntMan.EntityQuery<WGPilotDutyComponent>().Any(duty => duty.FocusTarget == near && duty.LoiterCenter?.EntityId == near), 600);
        await Server.WaitAssertion(() =>
        {
            Server.System<WGEncounterSystem>().End(encounter);
            SEntMan.DeleteEntity(prey);
            SEntMan.DeleteEntity(near);
        });
        await RunTicks(10);
    }
}
