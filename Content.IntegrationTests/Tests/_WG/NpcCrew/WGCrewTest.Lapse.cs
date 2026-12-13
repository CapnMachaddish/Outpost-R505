#nullable enable
using System.Numerics;
using Content.Server.NPC.Components;
using Content.Server.NPC.Systems;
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
            attacker = SEntMan.SpawnEntity("MobHuman", new EntityCoordinates(other, new Vector2(2.5f)));
            Server.System<NpcFactionSystem>().ClearFactions(attacker);
            var retaliation = SEntMan.GetComponent<NPCRetaliationComponent>(guard);
            Assert.That(Server.System<NPCRetaliationSystem>().TryRetaliate((guard, retaliation), attacker), Is.True);
            Assert.That(Server.System<NpcFactionSystem>().GetHostiles(guard), Does.Contain(attacker));
            var held = retaliation.AttackMemories;
            held[attacker] = STiming.CurTime;
        });
        await RunTicks(Ticks(1));
        await Server.WaitAssertion(() =>
        {
            var memories = SEntMan.GetComponent<NPCRetaliationComponent>(guard).AttackMemories;
            Assert.That(memories.ContainsKey(attacker), Is.False, "The memory is pruned.");
            Assert.That(Server.System<NpcFactionSystem>().GetHostiles(guard), Does.Not.Contain(attacker), "The grudge goes with it.");
            SEntMan.DeleteEntity(attacker);
        });
    }
}
