#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._WG.Wolfmed.Targeting;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Wolfmed.Targeting;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>Cyborgs aim at limbs to attack and to treat, and take hits whole, as they have no limbs (report 2510).</summary>
[TestFixture]
[TestOf(typeof(TargetingComponent))]
public sealed class BorgLimbAimTest
{
    private const string Borg = "BorgChassisMedical";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: BorgLimbAimTestNpc
  parent: BorgChassisMedical
  components:
  - type: HTN
    rootTask:
      task: IdleCompound
";

    /// <summary>What a cyborg hits and what it treats is the limb it aims at.</summary>
    [Test]
    public async Task AimPicksTheLimb()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borg = entMan.SpawnAttachedTo(Borg, map.GridCoords);
            var patient = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.GetComponent<TargetingComponent>(borg).Target = TargetBodyPart.LeftLeg;

            Assert.That(entMan.System<WoundTargetResolver>().TryResolve(patient, borg, out var hit), Is.True);
            Assert.That(entMan.System<WoundHealingSystem>().TryGetTargetedPart(patient, borg, out var treated), Is.True);
            Assert.That(treated, Is.EqualTo(hit));

            var part = entMan.GetComponent<BodyPartComponent>(hit);
            Assert.That((part.PartType, part.Symmetry), Is.EqualTo((BodyPartType.Leg, BodyPartSymmetry.Left)));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A hit aimed at any limb does a cyborg the damage it does with no aim, and is never evaded.</summary>
    [Test]
    public async Task HitsAreTakenWhole()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var damageable = entMan.System<DamageableSystem>();
            var attacker = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var blunt = new DamageSpecifier(server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt"), 30);

            var plain = entMan.SpawnAttachedTo(Borg, map.GridCoords);
            damageable.TryChangeDamage(plain, blunt);
            var expected = entMan.GetComponent<DamageableComponent>(plain).TotalDamage;
            Assert.That(expected, Is.GreaterThan(FixedPoint2.Zero));

            foreach (var zone in SharedTargetingSystem.GetValidParts())
            {
                var borg = entMan.SpawnAttachedTo(Borg, map.GridCoords);
                entMan.GetComponent<TargetingComponent>(attacker).Target = zone;
                Assert.That(damageable.TryChangeDamage(borg, blunt, origin: attacker, canEvade: true), Is.Not.Null, $"{zone}: evaded");
                Assert.That(entMan.GetComponent<DamageableComponent>(borg).TotalDamage, Is.EqualTo(expected), $"{zone}");
                entMan.DeleteEntity(borg);
            }

            var bodies = entMan.System<SharedBodySystem>();
            Assert.That(bodies.TakesLimbHits(plain), Is.False);
            Assert.That(bodies.TakesLimbHits(attacker), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A cyborg run by the computer moves its aim around the body, as other NPCs do.</summary>
    [Test]
    [TestOf(typeof(WolfmedNpcAimSystem))]
    public async Task NpcCyborgMovesItsAim()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;
        EntityUid npc = default;
        var seen = new HashSet<TargetBodyPart>();

        await server.WaitPost(() =>
        {
            // Only awake NPCs aim; with no player connected this one would sleep.
            server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.NPCPauseWhenNoPlayersInRange, false);
            npc = entMan.SpawnAttachedTo("BorgLimbAimTestNpc", map.GridCoords);
        });

        for (var i = 0; i < 30; i++)
        {
            await pair.RunTicksSync(30);
            await server.WaitPost(() => seen.Add(entMan.GetComponent<TargetingComponent>(npc).Target));
        }

        Assert.That(seen, Has.Count.GreaterThanOrEqualTo(3), "the cyborg's aim barely moved off one part.");
        await pair.CleanReturnAsync();
    }
}
