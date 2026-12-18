#nullable enable
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Shared._Mono.Company;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    /// <summary>
    /// Two NPC crews of one faction never take each other's stray rounds for an attack, however many pass. A hull of
    /// that faction nobody flies gets no such pass, and neither does one with a player aboard.
    /// </summary>
    [Test]
    public async Task CrewsOfOneFactionNeverTakeStraysForAnAttack()
    {
        var first = await CreateDeck(new Vector2(1420, 1820), 7, true);
        var second = await CreateDeck(new Vector2(1480, 1820), 7, true);
        var empty = await CreateDeck(new Vector2(1540, 1820), 7, true);
        var manned = await CreateDeck(new Vector2(1600, 1820), 7, true);
        var alerts = Server.System<WGCrewAlertSystem>();
        await Server.WaitAssertion(() =>
        {
            foreach (var deck in new[] { first, second, empty, manned })
                SEntMan.EnsureComponent<CompanyComponent>(deck).CompanyName = "WGAshfallReavers";

            ConvoyCrew(first, "WGCrewGunner", "first");
            ConvoyCrew(second, "WGCrewGunner", "second");
            ConvoyCrew(manned, "WGCrewGunner", "manned");

            Assert.That(alerts.NpcFlown(second), Is.True);
            Assert.That(alerts.NpcFlown(empty), Is.False, "A hull with no crew is flown by nobody.");
            Assert.That(alerts.Unmeant(first, second), Is.True);
        });

        // Hits further apart than one burst each count as a stray: twice what a ship of the faction is allowed.
        for (var i = 0; i < WGCrewAlertSystem.StrayHits * 2; i++)
        {
            await Server.WaitAssertion(() =>
                Assert.That(alerts.ReportIncomingFire(first, "first", second), Is.False, $"A wingmate's miss {i + 1} is never an attack."));
            await RunTicks(Ticks(0.6));
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(alerts.IsAttacker(first, second), Is.False);
            Assert.That(alerts.IsExcused(first, second), Is.True);

            // A hull of the faction that nobody flies gets no such pass: its fire goes by the usual count of strays.
            Assert.That(alerts.Unmeant(first, empty), Is.False);

            Assert.That(alerts.NpcFlown(manned), Is.True);
            Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, new EntityCoordinates(manned, new Vector2(0.5f, 0.5f)));
        });

        // Long enough for the ship's people to be counted again.
        await RunTicks(Ticks(1.5));
        await Server.WaitAssertion(() =>
        {
            Assert.That(alerts.NpcFlown(manned), Is.False, "A player aboard may be at the guns.");
            Assert.That(alerts.Unmeant(first, manned), Is.False);
        });
    }

    /// <summary>A ship that is there for players takes no NPC crew's fire for an attack, whatever their factions, and its own strays are let pass too.</summary>
    [Test]
    public async Task TruceShipsAndNpcCrewsLetEachOthersStraysPass()
    {
        var quarry = await CreateDeck(new Vector2(1420, 1900), 7, true);
        var patrol = await CreateDeck(new Vector2(1480, 1900), 7, true);
        var other = await CreateDeck(new Vector2(1540, 1900), 7, true);
        var alerts = Server.System<WGCrewAlertSystem>();
        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<CompanyComponent>(patrol).CompanyName = "TSF";
            SEntMan.EnsureComponent<CompanyComponent>(other).CompanyName = "PDV";
            SEntMan.EnsureComponent<WGCrewTruceComponent>(quarry);
            ConvoyCrew(quarry, "WGCrewGunner", "quarry");
            ConvoyCrew(patrol, "WGCrewGunner", "patrol");
            ConvoyCrew(other, "WGCrewGunner", "other");

            for (var i = 0; i < 20; i++)
            {
                Assert.That(alerts.ReportIncomingFire(quarry, "quarry", patrol), Is.False, "A patrol's miss is no attack on the quarry.");
                Assert.That(alerts.ReportIncomingFire(patrol, "patrol", quarry), Is.False, "Nor the quarry's on the patrol.");
            }

            Assert.That(alerts.Unmeant(patrol, other), Is.False, "Two navies with no truce between them excuse nothing.");
            Assert.That(alerts.ReportIncomingFire(patrol, "patrol", other), Is.True);

            // A crew that has taken the quarry for a hostile is shooting at it on purpose: that is an attack.
            alerts.ReportShipThreat(patrol, "patrol", quarry);
            Assert.That(alerts.Unmeant(quarry, patrol), Is.False, "Fire from a crew hunting the quarry is meant.");
            Assert.That(alerts.ReportIncomingFire(quarry, "quarry", patrol), Is.True);
        });
    }
}
