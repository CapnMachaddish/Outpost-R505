#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceOni.OpenHands;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.OpenHands;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Standing;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>Empty Oni hands hit and guard like a weapon, and whoever is sent off stops short of whatever is in the way.</summary>
[TestFixture]
[TestOf(typeof(WGPersonMoveSystem))]
public sealed class OpenHandsTest
{
    private sealed record Rig(IEntityManager Entities, WGMeleeCombatSystem Combat, WGPersonMoveSystem Move, EntityUid Oni, EntityUid Target)
    {
        public float Hurt
        {
            get
            {
                var total = Entities.GetComponent<DamageableComponent>(Target).TotalDamage;
                return total.Float();
            }
        }

        public float X => Entities.System<SharedTransformSystem>().GetWorldPosition(Target).X;

        /// <summary>Throws the target three tiles east, as River does.</summary>
        public bool Throw()
        {
            return Move.TrySend(Oni, Target, new Vector2(1f, 0f), 3f, 9f, TimeSpan.FromSeconds(1.5), 10f);
        }
    }

    /// <summary>An Oni, and east of them someone to throw.</summary>
    private static async Task<(Rig Rig, float Floor)> Setup(TestPair pair, int x, int? wall = null, string solid = "WallSolid")
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        Rig rig = null!;
        var floor = 0f;
        await server.WaitPost(() =>
        {
            if (wall is { } at)
            {
                for (var y = -1; y <= 1; y++)
                {
                    entMan.SpawnAttachedTo(solid, OniTestFloor.At(map, at, y));
                    entMan.SpawnAttachedTo("WallSolid", OniTestFloor.At(map, at + 1, y)); // a second hit, farther away
                }
            }

            var oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, x - 1));
            var target = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, x));
            rig = new Rig(entMan, server.System<WGMeleeCombatSystem>(), server.System<WGPersonMoveSystem>(), oni, target);
            floor = entMan.System<SharedTransformSystem>().GetWorldPosition(map.Grid.Owner).X;
        });
        await pair.RunTicksSync(10);
        return (rig, floor);
    }

    [Test]
    public async Task EmptyHandsHitLikeAWeapon()
    {
        await using var pair = await PoolManager.GetServerClient();
        var (rig, _) = await Setup(pair, 0);

        await pair.Server.WaitAssertion(() =>
        {
            var melee = rig.Entities.System<SharedMeleeWeaponSystem>();
            float Punch(EntityUid uid) => melee.GetDamage(uid, uid).GetTotal().Float();
            Assert.That(Punch(rig.Oni), Is.EqualTo(11f).Within(0.05f));
            // Strikes open a concussion at 0.8 of the usual line.
            var line = pair.Server.ProtoMan.Index<WolfmedWoundRulePrototype>("WGWolfmedRuleConcussion").MinDamage.Float();
            Assert.That(Punch(rig.Oni), Is.LessThan(line * 0.8f), "a light punch to the head knocks people down");
            Assert.That(rig.Combat.Stat(rig.Oni, rig.Oni, WGMeleeStat.UnarmedGuardMultiplier), Is.EqualTo(1f));
            Assert.That(rig.Combat.Stat(rig.Target, rig.Target, WGMeleeStat.UnarmedGuardMultiplier), Is.EqualTo(2f), "changed it for a Human");

            Assert.That(rig.Combat.SetFistMode(rig.Oni, "WGMeleeModeMountain"), Is.True);
            Assert.That(rig.Combat.FistsWindUp(rig.Oni), Is.True);
            var tool = rig.Entities.SpawnAttachedTo("Crowbar", rig.Entities.GetComponent<TransformComponent>(rig.Oni).Coordinates);
            Assert.That(rig.Entities.System<SharedHandsSystem>().TryPickupAnyHand(rig.Oni, tool, checkActionBlocker: false, animate: false), Is.True);
            Assert.That(Punch(rig.Oni), Is.EqualTo(5.5f).Within(0.05f), "one full hand still counted as empty");
            Assert.That(rig.Combat.Stat(rig.Oni, rig.Oni, WGMeleeStat.UnarmedGuardMultiplier), Is.EqualTo(2f));
            Assert.That(rig.Combat.CurrentMode(rig.Oni, rig.Oni).ID, Is.EqualTo("WGMeleeModePlainHands"), "a school with something in one hand");
            Assert.That(rig.Combat.FistsWindUp(rig.Oni), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NobodyIsMovedTwice()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var (rig, floor) = await Setup(pair, -1);
        var start = 0f;

        await server.WaitAssertion(() =>
        {
            start = rig.X;
            Assert.That(rig.Throw(), Is.True);
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rig.X - start, Is.InRange(2f, 3.05f), "flew too far or not at all");
            Assert.That(rig.Entities.System<StandingStateSystem>().IsDown(rig.Target), Is.True, "landed on their feet");
            Assert.That(rig.Entities.System<WGMoveRulesSystem>().CanMove(rig.Oni, rig.Target), Is.False, "moved again at once");
        });
        await pair.RunSeconds(5.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rig.Entities.System<WGMoveRulesSystem>().CanMove(rig.Oni, rig.Target), Is.True, "never open to it again");
            Assert.That(rig.X, Is.LessThan(floor + 4f), "left the floor");
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("WallSolid")]
    [TestCase("Airlock")]
    public async Task SomethingSolidStopsAndHurts(string solid)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var (rig, floor) = await Setup(pair, -1, wall: 1, solid: solid);

        await server.WaitAssertion(() => Assert.That(rig.Throw(), Is.True));
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rig.X, Is.LessThan(floor + 1f), "went into it or through it");
            Assert.That(rig.Hurt, Is.GreaterThan(0f), "it didn't hurt");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NobodyIsThrownOffTheDeck()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var (rig, floor) = await Setup(pair, 2);

        await server.WaitAssertion(() => Assert.That(rig.Throw(), Is.True));
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() => Assert.That(rig.X, Is.LessThan(floor + 4f), "thrown off the deck"));

        await pair.CleanReturnAsync();
    }
}
