#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server._WG.Numob;
using Content.Server._WG.Remade.Holds;
using Content.Server._WG.Remade.Pack;
using Content.Server.NPC.HTN;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Remade;

/// <summary>
/// How the Remade hunt on numob: the common ones are its stalker family and the big ones wait for nobody; one that is
/// hiding goes for a turned back, runs for the others when it is watched, and comes in when someone is pinned.
/// </summary>
[TestFixture]
public sealed class PackTest
{
    private const string Slasher = "WGRemadeSlasher";

    private static void Face(IEntityManager entMan, EntityUid uid, EntityUid at)
    {
        var transforms = entMan.System<SharedTransformSystem>();
        var offset = transforms.GetWorldPosition(at) - transforms.GetWorldPosition(uid);
        transforms.SetWorldRotation(uid, offset.ToWorldAngle());
    }

    private static void FaceAwayFrom(IEntityManager entMan, EntityUid uid, EntityUid from)
    {
        var transforms = entMan.System<SharedTransformSystem>();
        var offset = transforms.GetWorldPosition(uid) - transforms.GetWorldPosition(from);
        transforms.SetWorldRotation(uid, offset.ToWorldAngle());
    }

    /// <summary>A slasher hiding from a carp that numob has told it of, awake with its planning off and all the time in the world.</summary>
    private static (EntityUid Slasher, EntityUid Prey, MobLurkComponent Lurk, WGRemadeStalkComponent Stalk) Lurker(
        IEntityManager entMan, IGameTiming timing, TestMapData map, int row)
    {
        var slasher = NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, 2, row), awake: true);
        var prey = entMan.SpawnAttachedTo("MobCarp", NumobTestKit.Tile(map, 10, row));
        // The prey only stands where the test puts it, facing the way the test turns it.
        if (entMan.TryGetComponent<HTNComponent>(prey, out var preyHtn))
        {
            preyHtn.Enabled = false;
            entMan.System<Content.Server.NPC.Systems.NPCSystem>().SleepNPC(prey, preyHtn);
        }

        var lurk = entMan.GetComponent<MobLurkComponent>(slasher);
        lurk.Patience = TimeSpan.FromMinutes(10);
        entMan.GetComponent<MobPackComponent>(slasher).ShadowTime = TimeSpan.FromMinutes(10);
        NumobTestKit.Freeze(entMan, timing, slasher, prey);
        entMan.GetComponent<MobSensesComponent>(slasher).HostileDistance = 8f;
        Assert.That(entMan.System<MobLurkSystem>().Reassess(slasher), Is.True, "a lone slasher with prey in notice range didn't hide.");
        return (slasher, prey, lurk, entMan.GetComponent<WGRemadeStalkComponent>(slasher));
    }

    [Test]
    public async Task TheCommonRemadeStalkAndTheBigOnesWaitForNobody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 12, 6);
            foreach (var proto in new[] { Slasher, "WGRemadeSlasherEnhanced", "WGRemadeSlasherCarrion", "WGRemadeLeaper", "WGRemadeHopper" })
            {
                var mob = NumobTestKit.Mob(entMan, proto, NumobTestKit.Tile(map, 1, 1));
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.GetComponent<NumobComponent>(mob).ActiveFamily?.Id, Is.EqualTo("Remade"), $"{proto} isn't in the Remade family.");
                    Assert.That(entMan.HasComponent<MobLurkComponent>(mob), Is.True, $"{proto} doesn't lurk.");
                    Assert.That(entMan.HasComponent<MobPackComponent>(mob), Is.True, $"{proto} doesn't hunt in a pack.");
                    Assert.That(entMan.HasComponent<MobCommsComponent>(mob), Is.True, $"{proto} can't call the others.");
                    Assert.That(entMan.HasComponent<WGRemadeStalkComponent>(mob), Is.True, $"{proto} has none of the Remade's own stalking.");
                    Assert.That(entMan.TryGetComponent<MobSquadComponent>(mob, out var squad) && squad.Melee, Is.True, $"{proto} doesn't take turns at a victim.");
                });
                entMan.DeleteEntity(mob);
            }

            foreach (var proto in new[] { "WGRemadeBrute", "WGRemadeBruteFlesh", "WGRemadeTwitcher", "WGRemadeHunter", "WGRemadeMender", "WGRemadeDivider", "WGRemadeDividerArm", "WGRemadeTripod", "WGRemadeUndying", "WGRemadeExploder", "WGRemadePuker" })
            {
                var mob = NumobTestKit.Mob(entMan, proto, NumobTestKit.Tile(map, 1, 1));
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.GetComponent<NumobComponent>(mob).ActiveFamily?.Id, Is.EqualTo("WGRemadeElites"), $"{proto} isn't one of the elites.");
                    Assert.That(entMan.HasComponent<MobLurkComponent>(mob), Is.False, $"{proto} hides from its prey.");
                    Assert.That(entMan.HasComponent<MobPackComponent>(mob), Is.False, $"{proto} waits for a pack.");
                    Assert.That(entMan.HasComponent<MobSquadComponent>(mob), Is.False, $"{proto} waits its turn.");
                    Assert.That(entMan.System<WGRemadeStalkSystem>().HoldsBack(mob), Is.False);
                });
                entMan.DeleteEntity(mob);
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ThreeStrikeOneVictimAndTheRestWaitTheirTurn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        var stalk = entMan.System<WGRemadeStalkSystem>();
        var squads = entMan.System<MobSquadSystem>();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 12, 6);
            var prey = entMan.SpawnAttachedTo("MobCarp", NumobTestKit.Tile(map, 6, 3));
            var pack = new List<EntityUid>();
            foreach (var (x, y) in new[] { (5, 3), (7, 3), (6, 4), (6, 2), (4, 3) })
            {
                var mob = NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, x, y), awake: true);
                NumobTestKit.Freeze(entMan, timing, mob, prey);
                entMan.GetComponent<MobSensesComponent>(mob).Allies = 4;
                pack.Add(mob);
            }

            foreach (var mob in pack)
            {
                squads.Take((mob, entMan.GetComponent<MobSquadComponent>(mob)), prey);
            }

            var striking = pack.Count(mob => squads.Holds((mob, entMan.GetComponent<MobSquadComponent>(mob)), prey));
            Assert.That(striking, Is.EqualTo(3), $"{striking} of five have a place at the one victim.");
            foreach (var mob in pack)
            {
                var waits = !squads.Holds((mob, entMan.GetComponent<MobSquadComponent>(mob)), prey);
                Assert.That(stalk.WaitsItsTurn(mob), Is.EqualTo(waits));
                Assert.That(stalk.HoldsBack(mob), Is.EqualTo(waits), "one with no place may still charge or grab, or one with a place may not.");
            }

            // Alone with its prey it waits for nobody.
            var lone = NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, 1, 1), awake: true);
            NumobTestKit.Freeze(entMan, timing, lone, prey);
            Assert.That(stalk.WaitsItsTurn(lone), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OneThatHidesGoesForATurnedBackAndNotForOneThatWatchesIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        var stalks = entMan.System<WGRemadeStalkSystem>();
        (EntityUid Slasher, EntityUid Prey, MobLurkComponent Lurk, WGRemadeStalkComponent Stalk) watched = (default, default, null!, null!);
        (EntityUid Slasher, EntityUid Prey, MobLurkComponent Lurk, WGRemadeStalkComponent Stalk) unwatched = (default, default, null!, null!);
        (EntityUid Slasher, EntityUid Prey, MobLurkComponent Lurk, WGRemadeStalkComponent Stalk) floored = (default, default, null!, null!);

        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitAssertion(() =>
            {
                NumobTestKit.Floor(pair, map, 14, 30);
                // Far enough apart that neither is the other's ally in reach.
                watched = Lurker(entMan, timing, map, 2);
                unwatched = Lurker(entMan, timing, map, 26);
                Face(entMan, watched.Prey, watched.Slasher);
                FaceAwayFrom(entMan, unwatched.Prey, unwatched.Slasher);
                Assert.That(stalks.HoldsBack(watched.Slasher) && stalks.HoldsBack(unwatched.Slasher), Is.True);

                // A third, watched too, whose prey is floored.
                floored = Lurker(entMan, timing, map, 14);
                Face(entMan, floored.Prey, floored.Slasher);
                entMan.EnsureComponent<Content.Shared.Stunnable.KnockedDownComponent>(floored.Prey);
            });

            for (var second = 0; second < 4; second++)
            {
                await pair.RunSeconds(1f);
                await server.WaitPost(() =>
                {
                    Face(entMan, watched.Prey, watched.Slasher);
                    FaceAwayFrom(entMan, unwatched.Prey, unwatched.Slasher);
                });
            }

            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(unwatched.Stalk.Springs, Is.EqualTo(1), "it didn't go for a turned back.");
                    Assert.That(unwatched.Lurk.Committed, Is.True, "numob wasn't told it had gone in.");
                    Assert.That(stalks.HoldsBack(unwatched.Slasher), Is.False);

                    Assert.That(floored.Stalk.Springs, Is.EqualTo(1), "its prey was on the floor and it went on hiding.");
                    Assert.That(floored.Lurk.Committed, Is.True);

                    Assert.That(watched.Stalk.Springs, Is.EqualTo(0), "it went for someone looking straight at it.");
                    Assert.That(watched.Lurk.Lurking, Is.True, "watched, it stopped hiding.");
                });
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AWatchedOneRunsForTheOthersUntilItReachesThem()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        var stalks = entMan.System<WGRemadeStalkSystem>();
        var transforms = entMan.System<SharedTransformSystem>();
        (EntityUid Slasher, EntityUid Prey, MobLurkComponent Lurk, WGRemadeStalkComponent Stalk) bait = (default, default, null!, null!);
        EntityUid other = default;

        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitAssertion(() =>
            {
                NumobTestKit.Floor(pair, map, 14, 24);
                bait = Lurker(entMan, timing, map, 2);
                // Too far to be beside it, near enough to run to.
                other = NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, 2, 18), awake: true);
                Face(entMan, bait.Prey, bait.Slasher);
            });

            for (var second = 0; second < 5; second++)
            {
                await pair.RunSeconds(1f);
                await server.WaitPost(() => Face(entMan, bait.Prey, bait.Slasher));
            }

            await server.WaitAssertion(() =>
            {
                var blackboard = entMan.GetComponent<HTNComponent>(bait.Slasher).Blackboard;
                Assert.That(bait.Stalk.Lures, Is.EqualTo(1), "watched with another some way off, it never ran for it.");
                Assert.That(stalks.IsLuring(bait.Slasher), Is.True);
                Assert.That(bait.Stalk.LureTo, Is.EqualTo(other));
                Assert.That(blackboard.TryGetValue<EntityCoordinates>(WGRemadeStalkSystem.LureKey, out var to, entMan), Is.True, "the lure branch has nowhere to walk to.");
                Assert.That(Vector2.Distance(transforms.ToMapCoordinates(to).Position, transforms.GetWorldPosition(other)), Is.LessThan(0.5f));
                Assert.That(bait.Stalk.Springs, Is.EqualTo(0));

                // It gets there.
                transforms.SetCoordinates(bait.Slasher, NumobTestKit.Tile(map, 2, 16));
            });

            await pair.RunSeconds(1.5f);
            await server.WaitAssertion(() =>
            {
                var blackboard = entMan.GetComponent<HTNComponent>(bait.Slasher).Blackboard;
                Assert.That(stalks.IsLuring(bait.Slasher), Is.False, "it went on running after it reached the others.");
                Assert.That(blackboard.ContainsKey(WGRemadeStalkSystem.LureKey), Is.False, "the lure's place was left behind.");
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task APinBringsInTheOnesThatWereHiding()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        var holds = entMan.System<WGRemadeHoldSystem>();
        var stalks = entMan.System<WGRemadeStalkSystem>();

        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitAssertion(() =>
            {
                NumobTestKit.Floor(pair, map, 30, 14);
                var hider = Lurker(entMan, timing, map, 2);
                var victim = entMan.SpawnAttachedTo("MobCarp", NumobTestKit.Tile(map, 6, 8));
                var holder = NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, 7, 8), awake: true);
                // Out of reach of the call.
                var far = NumobTestKit.Mob(entMan, Slasher, NumobTestKit.Tile(map, 29, 13), awake: true);
                var farLurk = entMan.GetComponent<MobLurkComponent>(far);
                farLurk.Lurking = true;

                Assert.That(holds.TryPin(holder, victim, 50, 1.5f, 5f), Is.True);
                Assert.Multiple(() =>
                {
                    Assert.That(hider.Lurk.Committed, Is.True, "someone was pinned beside it and it went on hiding.");
                    Assert.That(stalks.HoldsBack(hider.Slasher), Is.False);
                    Assert.That(entMan.GetComponent<MobSensesComponent>(hider.Slasher).Known.Exists(known => known.Uid == victim), Is.True, "it wasn't told who was pinned.");
                    Assert.That(farLurk.Lurking, Is.True, "one far out of earshot came in too.");
                });
            });
        });
        await pair.CleanReturnAsync();
    }
}
