#nullable enable
using System;
using System.Numerics;
using Content.Server._WG.Numob;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    /// <summary>A crewman's hostility ends with his memory of the attack, not only the memory.</summary>
    [Test]
    public async Task ExpiredGrudgeIsDropped()
    {
        // Out of sight of each other, so no crew rule takes the attacker up again.
        var deck = await CreateDeck(new Vector2(500, 1900), 5, true);
        var other = await CreateDeck(new Vector2(800, 1900), 5, true);
        EntityUid guard = default, attacker = default;
        await Server.WaitAssertion(() =>
        {
            guard = ConvoyCrew(deck, "WGCrewDeckhand", "grudge", new Vector2(1.5f));
            attacker = SEntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(other, new Vector2(2.5f)));
            Server.System<NpcFactionSystem>().ClearFactions(attacker);
            // A crewman's grudge is numob's (MobAggroSystem.Grudge); a short one stands in for one that ran its course.
            var aggro = Server.System<MobAggroSystem>();
            aggro.Grudge(guard, attacker, STiming.CurTime + TimeSpan.FromSeconds(0.1));
            Assert.That(aggro.HasGrudge(guard, attacker), Is.True);
            Assert.That(Server.System<NpcFactionSystem>().GetHostiles(guard), Does.Contain(attacker));
        });
        await RunTicks(Ticks(1));
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<MobAggroSystem>().HasGrudge(guard, attacker), Is.False, "The grudge runs out.");
            Assert.That(Server.System<NpcFactionSystem>().GetHostiles(guard), Does.Not.Contain(attacker), "The hostility goes with it.");
            SEntMan.DeleteEntity(attacker);
        });
    }
}
