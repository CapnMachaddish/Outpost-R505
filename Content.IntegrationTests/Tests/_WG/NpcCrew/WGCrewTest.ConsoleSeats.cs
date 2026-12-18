#nullable enable
using System.Numerics;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.NPC.HTN;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    private const string SeatChair = "Chair";

    /// <summary>A gunner walks to the chair at his console, sits in it, and gets up once the console is gone.</summary>
    [Test]
    public async Task GunnerSitsAtConsole()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 7, gravity: true);
        EntityUid gunner = default, console = default, chair = default;
        await Server.WaitPost(() =>
        {
            console = SEntMan.SpawnAtPosition("WGTestGunnery", new EntityCoordinates(deck, new Vector2(3.5f)));
            chair = SEntMan.SpawnAtPosition(SeatChair, new EntityCoordinates(deck, new Vector2(3.5f, 2.5f)));
            gunner = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Gunner,
                new EntityCoordinates(deck, new Vector2(0.5f, 0.5f)), "seats")!.Value;
        });

        await WaitUntil(() => SEntMan.GetComponent<WGGunnerDutyComponent>(gunner).AtConsole
                && SEntMan.GetComponent<BuckleComponent>(gunner).BuckledTo == chair,
            600, () => $"The gunner should man the console from the chair. {Describe(gunner)}");

        await Server.WaitPost(() => SEntMan.DeleteEntity(console));
        await WaitUntil(() => SEntMan.GetComponent<BuckleComponent>(gunner).BuckledTo == null,
            60, () => $"The gunner should get up once his console is gone. {Describe(gunner)}");
    }

    /// <summary>With the only chair taken, a gunner mans the console on his feet and leaves the chair be.</summary>
    [Test]
    public async Task GunnerStandsWhenChairTaken()
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(6, 0), 7, gravity: true);
        EntityUid gunner = default, chair = default, sitter = default;
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            SEntMan.SpawnAtPosition("WGTestGunnery", new EntityCoordinates(deck, new Vector2(3.5f)));
            chair = SEntMan.SpawnAtPosition(SeatChair, new EntityCoordinates(deck, new Vector2(3.5f, 2.5f)));
            sitter = SEntMan.SpawnAtPosition("MobHuman", new EntityCoordinates(deck, new Vector2(3.5f, 2.5f)));
            Assert.That(Server.System<SharedBuckleSystem>().TryBuckle(sitter, sitter, chair, popup: false), Is.True);
            gunner = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Gunner,
                new EntityCoordinates(deck, new Vector2(0.5f, 0.5f)), "seats")!.Value;
        });

        await WaitUntil(() => SEntMan.GetComponent<WGGunnerDutyComponent>(gunner).AtConsole,
            600, () => $"The gunner should man the console standing. {Describe(gunner)}");
        await RunTicks(120);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WGGunnerDutyComponent>(gunner).AtConsole, Is.True, Describe(gunner));
            Assert.That(SEntMan.GetComponent<BuckleComponent>(gunner).BuckledTo, Is.Null);
            Assert.That(SEntMan.GetComponent<BuckleComponent>(sitter).BuckledTo, Is.EqualTo(chair));
        });
    }

    /// <summary>
    /// One chair between the helm and a gun console: the gunner sits first, then gives it up to the pilot and works his
    /// guns standing, without taking it back.
    /// </summary>
    [Test]
    public async Task PilotTakesSharedChairFromGunner()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 7, gravity: true);
        EntityUid gunner = default, chair = default, helm = default;
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<Content.Server.Shuttles.Components.ShuttleComponent>(deck);
            helm = SEntMan.SpawnAtPosition(TestHelm, new EntityCoordinates(deck, new Vector2(3.5f)));
            SEntMan.SpawnAtPosition("WGTestGunnery", new EntityCoordinates(deck, new Vector2(5.5f, 3.5f)));
            chair = SEntMan.SpawnAtPosition(SeatChair, new EntityCoordinates(deck, new Vector2(4.5f, 2.5f)));
            gunner = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Gunner,
                new EntityCoordinates(deck, new Vector2(6.5f, 0.5f)), "seats")!.Value;
        });
        await WaitUntil(() => SEntMan.GetComponent<WGGunnerDutyComponent>(gunner).AtConsole
                && SEntMan.GetComponent<BuckleComponent>(gunner).BuckledTo == chair,
            600, () => $"The gunner should man his console from the shared chair. {Describe(gunner)}");

        EntityUid pilot = default;
        await Server.WaitPost(() =>
        {
            pilot = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Pilot,
                new EntityCoordinates(deck, new Vector2(3.5f, 2.5f)), "seats")!.Value;
            SEntMan.GetComponent<HTNComponent>(pilot).Enabled = false;
        });
        await WaitUntil(() => Server.System<WGPilotDutySystem>().TryFindHelm(pilot, out var available) && available == helm,
            120, () => DescribePilot(pilot, helm));
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<WGPilotDutySystem>().TryTakeHelm(pilot, helm), Is.True, DescribePilot(pilot, helm)));
        await WaitUntil(() => SEntMan.GetComponent<BuckleComponent>(pilot).BuckledTo == chair,
            300, () => $"The pilot should take the shared chair from the gunner. {DescribePilot(pilot, helm)}");

        await RunTicks(240);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<BuckleComponent>(pilot).BuckledTo, Is.EqualTo(chair));
            Assert.That(Server.System<WGPilotDutySystem>().IsAtHelm(pilot), Is.True, DescribePilot(pilot, helm));
            Assert.That(SEntMan.GetComponent<BuckleComponent>(gunner).BuckledTo, Is.Null);
            Assert.That(SEntMan.GetComponent<WGGunnerDutyComponent>(gunner).AtConsole, Is.True, Describe(gunner));
        });
    }

    /// <summary>A pilot who takes the helm sits in the chair beside it and keeps flying; letting go gets him up.</summary>
    [Test]
    public async Task PilotSitsAtHelm()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 7, gravity: true);
        EntityUid pilot = default, helm = default, chair = default;
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<Content.Server.Shuttles.Components.ShuttleComponent>(deck);
            helm = SEntMan.SpawnAtPosition(TestHelm, new EntityCoordinates(deck, new Vector2(3.5f)));
            chair = SEntMan.SpawnAtPosition(SeatChair, new EntityCoordinates(deck, new Vector2(3.5f, 2.5f)));
            pilot = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Pilot,
                new EntityCoordinates(deck, new Vector2(2.5f, 3.5f)), "seats")!.Value;
            SEntMan.GetComponent<HTNComponent>(pilot).Enabled = false;
        });
        await WaitUntil(() => Server.System<WGPilotDutySystem>().TryFindHelm(pilot, out var available) && available == helm,
            120, () => DescribePilot(pilot, helm));

        await Server.WaitAssertion(() =>
            Assert.That(Server.System<WGPilotDutySystem>().TryTakeHelm(pilot, helm), Is.True, DescribePilot(pilot, helm)));
        await WaitUntil(() => SEntMan.GetComponent<BuckleComponent>(pilot).BuckledTo == chair,
            60, () => $"The pilot should sit in the chair at the helm. {DescribePilot(pilot, helm)}");
        await RunTicks(60);

        // Unbuckled by someone else, he waits out the 15 s on every path, then sits again on the next 3 s retry.
        var timing = Server.ResolveDependency<IGameTiming>();
        var unbuckledAt = TimeSpan.Zero;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<WGPilotDutySystem>().IsAtHelm(pilot), Is.True, DescribePilot(pilot, helm));
            Server.System<SharedBuckleSystem>().Unbuckle(pilot, null);
            unbuckledAt = timing.CurTime;
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<WGCrewSeatSystem>().TrySeat(pilot, helm), Is.False,
                "The take operator's seating should wait out the unbuckle delay too.");
            Assert.That(SEntMan.GetComponent<BuckleComponent>(pilot).BuckledTo, Is.Null);
        });
        await WaitUntil(() => SEntMan.GetComponent<BuckleComponent>(pilot).BuckledTo == chair,
            30 * timing.TickRate, () => $"The pilot should sit again after the delay. {DescribePilot(pilot, helm)}");
        await Server.WaitAssertion(() =>
        {
            var waited = timing.CurTime - unbuckledAt;
            Assert.That(waited, Is.GreaterThanOrEqualTo(TimeSpan.FromSeconds(15)), "He sat again before the 15 s delay.");
            Assert.That(waited, Is.LessThan(TimeSpan.FromSeconds(19)), "He should sit again within a 3 s retry of the delay.");
            Assert.That(Server.System<WGPilotDutySystem>().IsAtHelm(pilot), Is.True, DescribePilot(pilot, helm));
            Server.System<WGPilotDutySystem>().ReleaseHelm(pilot);
        });
        await WaitUntil(() => SEntMan.GetComponent<BuckleComponent>(pilot).BuckledTo == null,
            30, () => $"The pilot should get up once he lets go of the helm. {DescribePilot(pilot, helm)}");
    }
}
