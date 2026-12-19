#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Numob;
using Content.Shared.Damage;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// Squad confidence falls with members lost and hurt; below the squad's retreat level it retreats and below its rout
/// level it routs, and a mixed squad takes those levels from its most cautious member.
/// </summary>
[TestFixture]
[TestOf(typeof(MobSquadSystem))]
public sealed class NumobSquadTest
{
    [Test]
    public async Task ConfidenceDrivesRetreatAndRoutTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        var members = new EntityUid[4];
        EntityUid hostile = default;

        MobSquadGroup Group()
        {
            Assert.That(entMan.System<MobSquadSystem>().TryGetGroup(members[0], out var group), Is.True, "the squad broke up");
            return group!;
        }

        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitPost(() =>
            {
                NumobTestKit.Floor(pair, map, 20, 10);
                hostile = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 18, 5));
                for (var i = 0; i < members.Length; i++)
                {
                    members[i] = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 2 + i, 5), awake: true);
                }
            });

            await pair.RunSeconds(2.5f);
            await server.WaitAssertion(() =>
            {
                Assert.That(Group().Members, Is.EquivalentTo(members), "Precondition: the four make one squad.");
                foreach (var member in members)
                {
                    NumobTestKit.Freeze(entMan, timing, member, hostile);
                }
            });

            await pair.RunSeconds(1.5f);
            var full = 0f;
            await server.WaitAssertion(() =>
            {
                full = Group().Confidence;
                Assert.That(full, Is.GreaterThan(0.95f), "a whole, unhurt squad lacks confidence");
                Assert.That(Group().Retreating, Is.False);
                entMan.System<MobStateSystem>().ChangeMobState(members[3], MobState.Dead);
            });

            await pair.RunSeconds(1.5f);
            var lost = 0f;
            await server.WaitAssertion(() =>
            {
                lost = Group().Confidence;
                // The elected leader's bonus can lift a whole squad past the cap, so only a drop is asserted.
                Assert.That(lost, Is.LessThan(full), "losing a member did not lower confidence");
                Assert.That(Group().Retreating, Is.False, "the squad retreated above every member's retreat level");
                var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 20 } };
                entMan.System<DamageableSystem>().TryChangeDamage(members[0], hit, ignoreResistances: true);
            });

            await pair.RunSeconds(1.5f);
            var hurt = 0f;
            await server.WaitAssertion(() =>
            {
                hurt = Group().Confidence;
                Assert.That(hurt, Is.LessThan(lost), "a hurt member did not lower confidence");
                Assert.That(Group().Retreating, Is.False);

                // One cautious member: the whole squad retreats by his levels.
                var cautious = entMan.GetComponent<MobSquadComponent>(members[1]);
                Assert.That(hurt, Is.GreaterThan(entMan.GetComponent<MobSquadComponent>(members[0]).RetreatBelow),
                    "Precondition: the others' level is below the squad's confidence.");
                cautious.RetreatBelow = hurt + 0.05f;
                cautious.RecoverAbove = hurt + 0.1f;
            });

            await pair.RunSeconds(1.5f);
            await server.WaitAssertion(() =>
            {
                var group = Group();
                Assert.That(group.Retreating, Is.True, "the squad did not retreat by its most cautious member's level");
                Assert.That(group.Routing, Is.False);
                var roles = group.Members.Select(m => entMan.GetComponent<MobSquadComponent>(m).Role).ToList();
                Assert.That(roles, Does.Contain(MobSquadRole.FallBack), "nobody falls back in the retreat");

                var brittle = entMan.GetComponent<MobSquadComponent>(members[2]);
                brittle.RouteBelow = group.Confidence + 0.05f;
                // One loss in four must exceed the break threshold before a retreat becomes a rout.
                brittle.BreakShare = 0.2f;
            });

            await pair.RunSeconds(1.5f);
            await server.WaitAssertion(() =>
            {
                Assert.That(Group().Routing, Is.True, "below its rout level the squad did not rout");
                Assert.That(entMan.System<MobSquadSystem>().IsRouting(members[0]), Is.True);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Ordinary soldiers wait to replace a lost leader, and a lone survivor cannot elect itself.</summary>
    [Test]
    public async Task SuccessionWaitsForReplacement()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var members = new List<EntityUid>();
        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitPost(() =>
            {
                NumobTestKit.Floor(pair, map, 12, 8);
                for (var i = 0; i < 3; i++)
                {
                    var uid = NumobTestKit.Mob(em, NumobTestKit.Merc, NumobTestKit.Tile(map, 2 + i, 3), awake: true);
                    em.GetComponent<MobSquadComponent>(uid).Succession = TimeSpan.FromSeconds(4);
                    members.Add(uid);
                }
            });

            void LoseLeader()
            {
                var leader = members.Single(m => em.HasComponent<MobLeaderComponent>(m));
                Assert.That(em.GetComponent<MobLeaderComponent>(leader).Elected, Is.True);
                members.Remove(leader);
                em.System<MobStateSystem>().ChangeMobState(leader, MobState.Dead);
            }

            await pair.RunSeconds(2.5f);
            await server.WaitAssertion(LoseLeader);
            await pair.RunSeconds(2f);
            await server.WaitAssertion(() => Assert.That(members.Any(m => em.HasComponent<MobLeaderComponent>(m)), Is.False));
            await pair.RunSeconds(4f);
            await server.WaitAssertion(LoseLeader);
            await pair.RunSeconds(6f);
            await server.WaitAssertion(() => Assert.That(em.HasComponent<MobLeaderComponent>(members.Single()), Is.False));
        });
        await pair.CleanReturnAsync();
    }
}
