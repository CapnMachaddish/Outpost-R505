#nullable enable
using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Atmos.EntitySystems;
using Content.Server.NPC.HTN;
using Content.Shared._WG.NpcCrew;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    /// <summary>An idle crewman in safe air may sleep; an alert, bad air or leaving the ship keeps him awake.</summary>
    [Test]
    public async Task IdleCrewMaySleepUntilTheyHaveSomethingToDo()
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(6, 0), 5, gravity: true);
        var vacuum = await CreateDeck(new Vector2(20, 0), 5, gravity: true);
        var attacker = await CreateDeck(new Vector2(40, 0), 3, gravity: true);
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            var crew = Server.System<WGCrewSystem>();
            var sleep = Server.System<WGCrewSleepSystem>();
            var idle = crew.SpawnCrewman(WGCrewRoles.Deckhand, new EntityCoordinates(deck, new Vector2(2.5f)), "sleep")!.Value;
            var airless = crew.SpawnCrewman(WGCrewRoles.Deckhand, new EntityCoordinates(vacuum, new Vector2(2.5f)), "sleep")!.Value;
            SEntMan.GetComponent<HTNComponent>(idle).Enabled = false;
            SEntMan.GetComponent<HTNComponent>(airless).Enabled = false;

            Assert.That(sleep.StaysAwake(idle), Is.False, "Nothing to do in safe air.");
            Assert.That(sleep.StaysAwake(airless), Is.False, "A crewman kitted out for a post in vacuum may rest there.");
            SEntMan.RemoveComponent<WGCrewVoidKitComponent>(airless);
            Assert.That(sleep.StaysAwake(airless), Is.True, "Vacuum has to be walked out of.");

            Server.System<WGCrewAlertSystem>().ReportShipThreat(deck, "sleep", attacker);
            Assert.That(sleep.StaysAwake(idle), Is.True, "An alerted ship keeps its crew awake.");
            Assert.That(sleep.WakeOf(idle), Is.EqualTo(WGCrewWake.Full), "A fight needs full-rate thinking.");
        });
    }

    /// <summary>A new fire keeps a distant firefighter awake before an extinguisher is assigned.</summary>
    [Test]
    public async Task FireWakesIdleCrew()
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(70, 0), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            var crew = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
                new EntityCoordinates(deck, new Vector2(2.5f)), "fire")!.Value;
            var plank = SEntMan.SpawnAttachedTo("MaterialWoodPlank1", new EntityCoordinates(deck, new Vector2(3.5f)));
            Server.System<FlammableSystem>().Ignite(plank, plank);
            Assert.That(Server.System<WGCrewFireSystem>().Burns(deck), Is.True);
            Assert.That(Server.System<WGCrewSleepSystem>().WakeOf(crew), Is.EqualTo(WGCrewWake.Full));
        });
    }

    /// <summary>A walk back to the post is a chore: it keeps a crewman awake, but not at full rate.</summary>
    [Test]
    public async Task WalkingCrewNeedNotThinkAtFullRate()
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(6, 0), 11, gravity: true);
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            var sleep = Server.System<WGCrewSleepSystem>();
            var crew = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
                new EntityCoordinates(deck, new Vector2(1.5f)), "stroll")!.Value;
            SEntMan.GetComponent<HTNComponent>(crew).Enabled = false;
            Assert.That(sleep.WakeOf(crew), Is.EqualTo(WGCrewWake.None), "Precondition: it has nothing to do at its post.");

            Server.System<SharedTransformSystem>().SetCoordinates(crew, new EntityCoordinates(deck, new Vector2(9.5f)));
            Assert.That(sleep.WakeOf(crew), Is.EqualTo(WGCrewWake.Unhurried));
            Assert.That(sleep.StaysAwake(crew), Is.True);
        });
    }
}
