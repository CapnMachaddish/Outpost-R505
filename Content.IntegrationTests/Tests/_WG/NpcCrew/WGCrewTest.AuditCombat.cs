#nullable enable
using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server.NPC.Components;
using Content.Server.NPC.Systems;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    /// <summary>A crewman off his post's grid starts no fight, but answers whoever attacked him, in sight.</summary>
    [Test]
    public async Task OffPostCrewFightBackOnlyAgainstTheirAttacker()
    {
        var home = await CreateDeck(new Vector2(6, 0), 5, gravity: true);
        var away = await CreateDeck(new Vector2(6, 12), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var crew = ConvoyCrew(home, "WGCrewDeckhand", "off-post", new Vector2(1.5f));
            Server.System<SharedTransformSystem>().SetCoordinates(crew, new EntityCoordinates(away, new Vector2(1.5f)));
            var attacker = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(away, new Vector2(3.5f)));
            var bystander = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(away, new Vector2(3.5f, 1.5f)));
            var weapons = Server.System<WGCrewWeaponSystem>();
            Assert.That(weapons.CanSee(crew, attacker), Is.True, "Precondition: the attacker is in sight.");
            Assert.That(weapons.CanEngage(crew, attacker), Is.False, "Off his post he starts nothing.");

            var retaliation = SEntMan.GetComponent<NPCRetaliationComponent>(crew);
            // The crew hold the attack as numob's grudge, so upstream retaliation reports it handled elsewhere.
            Server.System<NPCRetaliationSystem>().TryRetaliate((crew, retaliation), attacker);
            Assert.That(Server.System<WGCrewSystem>().HasGrudge(crew, attacker), Is.True, "He holds the attack against him.");
            Assert.That(weapons.CanEngage(crew, attacker), Is.True, "He answers the one who attacked him.");
            Assert.That(weapons.CanEngage(crew, bystander), Is.False, "Only that one.");
        });
    }

    /// <summary>Hitscan damage names its gun as the origin; crew still count whoever holds the gun as the attacker.</summary>
    [Test]
    public async Task HitscanAttackersAreRegisteredThroughTheirGun()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var crew = ConvoyCrew(deck, "WGCrewDeckhand", "hitscan", new Vector2(1.5f));
            var attacker = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(3.5f)));
            var gun = SEntMan.SpawnAtPosition("WeaponPistolMk58", new EntityCoordinates(deck, new Vector2(3.5f, 1.5f)));
            Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(attacker, gun, checkActionBlocker: false), Is.True);
            var crews = Server.System<WGCrewSystem>();
            Assert.That(crews.Wielder(gun), Is.EqualTo(attacker));
            Assert.That(crews.Wielder(attacker), Is.EqualTo(attacker));

            var beam = new DamageSpecifier { DamageDict = { ["Heat"] = 5 } };
            Server.System<DamageableSystem>().TryChangeDamage(crew, beam, ignoreResistances: true, origin: gun);
            Assert.That(crews.HasGrudge(crew, attacker), Is.True, "Whoever held the gun is the attacker.");
            Assert.That(crews.HasGrudge(crew, gun), Is.False);
        });
    }

    /// <summary>
    /// The hunt for an unseen hostile takes as many of the crew as the opener's skill allows (one for a regular, two
    /// for a veteran, through the squad's hunter limit); the rest keep it known but held.
    /// </summary>
    [Test]
    public async Task UnseenHostileIsHuntedByAPartySizedBySkill()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 25, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var first = ConvoyCrew(deck, "WGCrewDeckhand", "hunt", new Vector2(1.5f));
            var second = ConvoyCrew(deck, "WGCrewDeckhand", "hunt", new Vector2(2.5f, 1.5f));
            var third = ConvoyCrew(deck, "WGCrewDeckhand", "hunt", new Vector2(3.5f, 1.5f));
            var hostile = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(22.5f)));
            var heard = STiming.CurTime + TimeSpan.FromSeconds(30);
            var weapons = Server.System<WGCrewWeaponSystem>();
            var senses = Server.System<MobSensesSystem>();
            // A radio report tells each of them where it is.
            foreach (var member in new[] { first, second, third })
                senses.Report(member, hostile, keepUntil: heard);

            void Sense(EntityUid member) => senses.Refresh(member, SEntMan.GetComponent<MobSensesComponent>(member));
            Assert.That(weapons.CanSee(first, hostile), Is.False, "Precondition: nobody sees the hostile.");
            Assert.That(weapons.CanEngage(first, hostile), Is.True);

            foreach (var member in new[] { first, second, third })
                Sense(member);
            Assert.That(SEntMan.GetComponent<MobSensesComponent>(first).Hostile, Is.EqualTo(hostile), "The first goes looking.");
            Assert.That(SEntMan.GetComponent<MobSensesComponent>(second).Hostile, Is.EqualTo(hostile), "A veteran hunt has room for two.");
            Assert.That(SEntMan.GetComponent<MobSensesComponent>(third).Hostile, Is.Null, "The rest hold.");
            Assert.That(senses.GetKnown(third, hostile)?.Held, Is.True, "The held hostile stays known.");

            var other = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(22.5f, 20.5f)));
            SEntMan.DeleteEntity(hostile);
            foreach (var member in new[] { first, second, third })
            {
                var crew = SEntMan.GetComponent<WGCrewComponent>(member);
                crew.Skill = WGCrewSkill.Regular;
                Server.System<NumobSystem>().ReapplyTraits(member);
                senses.Report(member, other, keepUntil: heard);
                SEntMan.GetComponent<MobSensesComponent>(member).Hostile = null;
            }

            foreach (var member in new[] { third, first, second })
                Sense(member);
            Assert.That(SEntMan.GetComponent<MobSensesComponent>(third).Hostile, Is.EqualTo(other), "A regular opens a hunt of one.");
            Assert.That(SEntMan.GetComponent<MobSensesComponent>(first).Hostile, Is.Null, "The rest hold.");
            Assert.That(SEntMan.GetComponent<MobSensesComponent>(second).Hostile, Is.Null, "The rest hold.");
        });
    }
}
