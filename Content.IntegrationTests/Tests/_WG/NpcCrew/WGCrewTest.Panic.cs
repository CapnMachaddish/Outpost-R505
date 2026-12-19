#nullable enable
using System.Numerics;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Shared._WG.NpcCrew;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    /// <summary>
    /// A crewman who never fights gets numob's wariness (<see cref="WGCrewSystem.ShelterTrait"/>), and an attack the
    /// crew answers makes him panic instead of holding a grudge, while a fighter beside him takes the attacker on.
    /// </summary>
    [Test]
    public async Task NeverCrewmanPanicsWhenTheCrewAnswersAnAttack()
    {
        var deck = await CreateDeck(new Vector2(560, 2100), 7, gravity: true);
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            var crew = Server.System<WGCrewSystem>();
            var coward = ConvoyCrew(deck, "WGCrewDeckhand", "panic", new Vector2(1.5f));
            var fighter = ConvoyCrew(deck, "WGCrewDeckhand", "panic", new Vector2(2.5f, 1.5f));
            crew.SetEngagement(coward, WGCrewEngagement.Never);
            var attacker = SEntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(deck, new Vector2(4.5f, 1.5f)));
            Server.System<NpcFactionSystem>().ClearFactions(attacker);

            Assert.That(SEntMan.HasComponent<MobWaryComponent>(coward), Is.True, "A crewman who never fights is wary.");
            Assert.That(SEntMan.HasComponent<MobWaryComponent>(fighter), Is.False, "A fighter is not.");
            Assert.That(crew.IsSheltering(coward), Is.False, "Precondition: calm before the attack.");

            crew.AnswerAttack(deck, "panic", attacker);
            Assert.That(crew.IsSheltering(coward), Is.True, "The coward panics.");
            Assert.That(crew.HasGrudge(coward, attacker), Is.False, "He holds no grudge.");
            Assert.That(crew.HasGrudge(fighter, attacker), Is.True, "The fighter takes the attacker on.");
            SEntMan.DeleteEntity(attacker);
        });
    }
}
