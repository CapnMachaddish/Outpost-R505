#nullable enable
using Content.Server._WG.ScratchTickets;
using Content.Shared._WG.ScratchTickets;
using Content.Shared.Materials;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.ScratchTickets;

/// <summary>The material reclaimer takes paper, flare guns and losing tickets, but no cash, IDs or tickets worth anything.</summary>
[TestFixture]
[TestOf(typeof(WGScratchTicketSystem))]
public sealed class ReclaimLitterTest
{
    private const string Reclaimer = "MaterialReclaimer";
    private const string Ticket = "WGScratchTicket";

    [Test]
    public async Task ReclaimerTakesLitter()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var whitelist = entMan.System<EntityWhitelistSystem>();
            var tickets = entMan.System<WGScratchTicketSystem>();
            var reclaimer = entMan.GetComponent<MaterialReclaimerComponent>(entMan.SpawnAttachedTo(Reclaimer, map.GridCoords));

            bool Takes(EntityUid item)
            {
                return !whitelist.IsWhitelistFail(reclaimer.Whitelist, item) && !whitelist.IsBlacklistPass(reclaimer.Blacklist, item);
            }

            EntityUid Scratched(int prize)
            {
                var uid = entMan.SpawnAttachedTo(Ticket, map.GridCoords);
                var ticket = entMan.GetComponent<WGScratchTicketComponent>(uid);
                ticket.Prize = prize;
                tickets.Reveal((uid, ticket), null);
                return uid;
            }

            Assert.Multiple(() =>
            {
                Assert.That(Takes(entMan.SpawnAttachedTo("Paper", map.GridCoords)), Is.True, "It refused paper.");
                Assert.That(Takes(entMan.SpawnAttachedTo("WeaponFlareGun", map.GridCoords)), Is.True, "It refused a flare gun.");
                Assert.That(Takes(Scratched(0)), Is.True, "It refused a losing ticket.");
                Assert.That(Takes(Scratched(1000)), Is.False, "It took a ticket that won.");
                Assert.That(Takes(entMan.SpawnAttachedTo(Ticket, map.GridCoords)), Is.False, "It took an unscratched ticket.");
                Assert.That(Takes(entMan.SpawnAttachedTo("SpaceCash1000", map.GridCoords)), Is.False, "It took cash.");
                Assert.That(Takes(entMan.SpawnAttachedTo("PassengerIDCard", map.GridCoords)), Is.False, "It took an ID card.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
