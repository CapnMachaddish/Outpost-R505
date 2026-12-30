#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server._WG.Numob;
using Content.Server._WG.Remade.Holds;
using Content.Server._WG.Remade.Prey;
using Content.Server.NPC.HTN;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Remade;

/// <summary>
/// What the Remade do with someone who is down: one drags them off to where more of its own are and lets go there, it
/// lets go sooner when it is hurt, a body with nowhere to be taken is eaten where it lies, and the big ones never drag.
/// </summary>
[TestFixture]
public sealed class PreyTest
{
    private const string Slasher = "WGRemadeSlasher";
    private const string Job = "RemadePrey";

    /// <summary>
    /// A human put down and kept alive: starved of air past going critical. A blow would land on one body part, which
    /// takes only so much, so whether it downed them would turn on which part it found.
    /// </summary>
    private static EntityUid Downed(IEntityManager entMan, EntityCoordinates at)
    {
        var human = entMan.SpawnAttachedTo("MobHuman", at);
        var damage = new DamageSpecifier { DamageDict = { ["Asphyxiation"] = FixedPoint2.New(130) } };
        entMan.System<DamageableSystem>().TryChangeDamage(human, damage, ignoreResistances: true);
        Assert.That(entMan.System<NumobSystem>().IsDowned(human), Is.True, "the test's human isn't down.");
        Assert.That(entMan.System<MobStateSystem>().IsDead(human), Is.False, "the test's human is dead.");
        return human;
    }

    private static bool Tows(IEntityManager entMan, EntityUid mob, EntityUid body)
    {
        return entMan.GetComponent<PullableComponent>(body).Puller == mob;
    }

    [Test]
    public async Task ADownedBodyIsDraggedToTheOthersAndEatenThere()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var prey = entMan.System<WGRemadePreySystem>();
        var holds = entMan.System<WGRemadeHoldSystem>();
        var transforms = entMan.System<SharedTransformSystem>();
        IMobJob job = prey;
        EntityUid slasher = default, body = default, den = default;
        WGRemadeTakesPreyComponent comp = default!;

        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitAssertion(() =>
            {
                NumobTestKit.Floor(pair, map, 30, 8);
                slasher = NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, 2, 2), awake: true);
                body = Downed(entMan, NumobTestKit.Tile(map, 5, 2));
                // The others, well off: three together, and one nearer on its own that it should pass over.
                den = NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, 26, 4), awake: true);
                NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, 27, 4), awake: true);
                NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, 26, 5), awake: true);
                NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, 16, 6), awake: true);
                comp = entMan.GetComponent<WGRemadeTakesPreyComponent>(slasher);
                // Only this one looks for a body.
                foreach (var other in entMan.EntityQuery<WGRemadeTakesPreyComponent>())
                {
                    if (other != comp)
                        other.NextCheck = TimeSpan.FromHours(1);
                }
            });

            await pair.RunSeconds(1.5f);
            await server.WaitAssertion(() =>
            {
                Assert.That(comp.Prey, Is.EqualTo(body), "it took no notice of someone down beside it.");
                Assert.That(comp.Feeding, Is.False, "with others to take the body to, it stayed to eat.");
                Assert.That(prey.Stage(slasher), Is.EqualTo(WGRemadePreyStage.Seek));
                Assert.That(comp.Den, Is.Not.Null);
                var denAt = transforms.GetWorldPosition(comp.Den!.Value);
                Assert.That(Vector2.Distance(denAt, transforms.GetWorldPosition(den)), Is.LessThan(2f), "it chose the one on its own over the three together.");
                Assert.That(job.Goal(slasher, out var goal, out _), Is.True);
                Assert.That(Vector2.Distance(transforms.ToMapCoordinates(goal).Position, transforms.GetWorldPosition(body)), Is.LessThan(0.5f), "it isn't walking to the body.");

                // It gets there and takes hold.
                transforms.SetCoordinates(slasher, NumobTestKit.Tile(map, 4, 2));
                job.Act(slasher, nameof(WGRemadePreyStage.Seek));
                Assert.That(Tows(entMan, slasher, body), Is.True, "beside the body, it didn't take hold of it.");
                Assert.That(prey.Stage(slasher), Is.EqualTo(WGRemadePreyStage.Drag));
                Assert.That(job.Goal(slasher, out goal, out _), Is.True);
                Assert.That(Vector2.Distance(transforms.ToMapCoordinates(goal).Position, denAt), Is.LessThan(0.5f), "with the body in hand, it isn't making for the others.");

                // Making off with it, it fights nobody.
                var hostiles = new List<EntityUid> { den };
                var sense = new MobSenseHostilesEvent(hostiles, new List<MobKnownHostile>(), new HashSet<EntityUid>());
                entMan.EventBus.RaiseLocalEvent(slasher, ref sense);
                Assert.That(sense.Hostiles, Is.Empty, "it would stop to fight with a body in tow.");
                Assert.That(sense.Held, Does.Contain(den));

                // It arrives among the others.
                transforms.SetCoordinates(slasher, NumobTestKit.Tile(map, 25, 4));
                transforms.SetCoordinates(body, NumobTestKit.Tile(map, 24, 4));
                job.Act(slasher, nameof(WGRemadePreyStage.Drag));
                Assert.That(Tows(entMan, slasher, body), Is.False, "among the others, it kept hold of the body.");
                Assert.That(prey.Stage(slasher), Is.EqualTo(WGRemadePreyStage.Feed), "it brought the body and didn't stay to eat.");
                Assert.That(holds.MayDrag(body), Is.False, "a body just brought in could be dragged off again at once.");

                var hurtBefore = LimbsTest.Total(pair, body);
                Assert.That(job.Act(slasher, nameof(WGRemadePreyStage.Feed)), Is.EqualTo(HTNOperatorStatus.Continuing), "it took one bite and left.");
                Assert.That(comp.Feeds, Is.EqualTo(1));
                Assert.That(LimbsTest.Total(pair, body), Is.GreaterThan(hurtBefore), "its bite did nothing.");
                Assert.That(entMan.GetComponent<WGRemadeHeldComponent>(body).HelplessUntil, Is.GreaterThan(server.ResolveDependency<IGameTiming>().CurTime),
                    "the body it eats isn't marked for the swarm.");
            });
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A Remade standing on the body it finds takes it. Nothing can stand nearer, and asking the lookup for what is
    /// within no distance at all faults.
    /// </summary>
    [Test]
    public async Task ARemadeOnTopOfTheBodyTakesIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid body = default;
        WGRemadeTakesPreyComponent comp = default!;

        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitAssertion(() =>
            {
                NumobTestKit.Floor(pair, map, 30, 8);
                var slasher = NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, 5, 2), awake: true);
                body = Downed(entMan, NumobTestKit.Tile(map, 5, 2));
                // Somewhere to take the body, so it weighs dragging it and looks for a nearer one to leave it to.
                var den = NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, 26, 4), awake: true);
                entMan.GetComponent<WGRemadeTakesPreyComponent>(den).NextCheck = TimeSpan.FromHours(1);
                comp = entMan.GetComponent<WGRemadeTakesPreyComponent>(slasher);
                comp.NextCheck = TimeSpan.Zero;
            });

            await pair.RunSeconds(1.5f);
            await server.WaitAssertion(() =>
            {
                Assert.That(comp.Prey, Is.EqualTo(body), "standing on someone down, it took no notice of them.");
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NoMoreThanTwoTakeOneBody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid body = default;
        var pack = new List<EntityUid>();

        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitAssertion(() =>
            {
                NumobTestKit.Floor(pair, map, 12, 8);
                body = Downed(entMan, NumobTestKit.Tile(map, 5, 3));
                foreach (var (x, y) in new[] { (3, 3), (7, 3), (5, 5), (5, 1), (3, 5) })
                {
                    pack.Add(NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, x, y), awake: true));
                }
            });

            await pair.RunSeconds(4f);
            await server.WaitAssertion(() =>
            {
                var on = pack.Count(mob => entMan.GetComponent<WGRemadeTakesPreyComponent>(mob).Prey == body);
                Assert.That(on, Is.EqualTo(2), $"{on} of five Remade took the one body.");
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ItLetsGoWhenHurtEatsWhereThereIsNowhereToGoAndTheBigOnesNeverDrag()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var prey = entMan.System<WGRemadePreySystem>();
        var transforms = entMan.System<SharedTransformSystem>();
        IMobJob job = prey;
        EntityUid dragger = default, dragged = default, brute = default, bruteBody = default;
        WGRemadeTakesPreyComponent comp = default!;

        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitAssertion(() =>
            {
                NumobTestKit.Floor(pair, map, 30, 30);
                dragger = NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, 2, 2), awake: true);
                dragged = Downed(entMan, NumobTestKit.Tile(map, 3, 2));
                // A brute with a body of its own, far enough off to be somewhere to drag to.
                brute = NumobTestKit.Mob(entMan, "WGRemadeBrute", NumobTestKit.Tile(map, 20, 26), awake: true);
                bruteBody = Downed(entMan, NumobTestKit.Tile(map, 21, 26));
                comp = entMan.GetComponent<WGRemadeTakesPreyComponent>(dragger);
            });

            await pair.RunSeconds(1.5f);
            await server.WaitAssertion(() =>
            {
                var bruteComp = entMan.GetComponent<WGRemadeTakesPreyComponent>(brute);
                Assert.That(bruteComp.Drags, Is.False);
                Assert.That(bruteComp.Prey, Is.EqualTo(bruteBody), "the brute took no notice of the body beside it.");
                Assert.That(prey.Stage(brute), Is.EqualTo(WGRemadePreyStage.Feed), "a brute went to carry a body off.");

                Assert.That(comp.Prey, Is.EqualTo(dragged));
                Assert.That(comp.Den, Is.EqualTo(brute), "the brute across the deck wasn't somewhere to take the body.");
                job.Act(dragger, nameof(WGRemadePreyStage.Seek));
                Assert.That(Tows(entMan, dragger, dragged), Is.True);

                // Shot at as it makes off, in the arm: the chest shrugs off too much of it for it to let go.
                LimbsTest.Hit(pair, dragger, "Piercing", 60, TargetBodyPart.LeftArm, bruteBody);
            });

            await pair.RunSeconds(1.5f);
            await server.WaitAssertion(() =>
            {
                Assert.That(Tows(entMan, dragger, dragged), Is.False, "hurt, it kept dragging.");
                Assert.That(comp.Prey, Is.Null, "hurt, it didn't give the body up.");

                // The brute gone, there is nowhere to take a body: the next one is eaten where it lies.
                entMan.DeleteEntity(brute);
                Downed(entMan, NumobTestKit.Tile(map, 2, 3));
                entMan.DeleteEntity(dragged);
                comp.NextCheck = TimeSpan.Zero;
            });

            await pair.RunSeconds(1.5f);
            await server.WaitAssertion(() =>
            {
                Assert.That(comp.Prey, Is.Not.Null, "it ignored a body with nowhere to take it.");
                Assert.That(prey.Stage(dragger), Is.EqualTo(WGRemadePreyStage.Feed), "with nowhere to take the body, it didn't settle to eat.");
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ARemadeLeftToItselfDragsSomeoneDownTowardsTheOthers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var transforms = entMan.System<SharedTransformSystem>();
        EntityUid slasher = default, body = default, den = default;
        var start = Vector2.Zero;

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.NPCEnabled, true);
            NumobTestKit.Floor(pair, map, 34, 9);
        });

        // It leaves a body alone for 45 s once it finds no path, so the deck's navmesh comes first.
        await pair.RunSeconds(1f);
        await server.WaitPost(() =>
        {
            // Someone to keep the deck awake, out of the way.
            LimbsTest.SpawnCrewman(pair, NumobTestKit.Tile(map, 16, 8));
            slasher = entMan.SpawnAttachedTo(Slasher, NumobTestKit.Tile(map, 3, 2));
            body = Downed(entMan, NumobTestKit.Tile(map, 5, 2));
            den = entMan.SpawnAttachedTo(Slasher, NumobTestKit.Tile(map, 30, 2));
            entMan.SpawnAttachedTo(Slasher, NumobTestKit.Tile(map, 31, 2));
            // The others stay where they are: only the one beside the body thinks.
            foreach (var other in new[] { den })
            {
                var htn = entMan.GetComponent<HTNComponent>(other);
                htn.Enabled = false;
            }

            start = transforms.GetWorldPosition(body);
        });

        // Numob puts its traits on a mob at its next update, not as it spawns.
        await pair.RunSeconds(1f);
        var comp = entMan.GetComponent<WGRemadeTakesPreyComponent>(slasher);
        var towed = false;
        await LimbsTest.RunUntil(pair, () =>
        {
            towed |= entMan.TryGetComponent<PullableComponent>(body, out var pullable) && pullable.Puller == slasher;
            return Vector2.Distance(transforms.GetWorldPosition(body), start) > 8f || comp.Dragged > 0 && comp.Feeding;
        }, 45);

        await server.WaitAssertion(() =>
        {
            var moved = transforms.GetWorldPosition(body) - start;
            Assert.That(towed, Is.True, $"it never took hold of the body: stage {entMan.System<WGRemadePreySystem>().Stage(slasher)}, prey {comp.Prey}, den {comp.Den}, feeding {comp.Feeding}, drags {comp.Dragged}, body dead {entMan.System<MobStateSystem>().IsDead(body)}, moved {moved}, {WGRemadeDirectorTest.Describe(pair, slasher)}.");
            Assert.That(moved.X, Is.GreaterThan(4f), $"the body wasn't dragged towards the others: moved {moved}.");
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            server.CfgMan.SetCVar(CCVars.NPCEnabled, false);
        });
        await pair.CleanReturnAsync();
    }
}
