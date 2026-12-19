#nullable enable
using System.Collections.Generic;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;
using Content.Server.NPC.HTN;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Damage;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// The behaviour state machines numob steps outside the HTN: wary, dormant, lurk, pack shadowing, the group registry,
/// the search a lost hostile starts, bark cooldowns and difficulty scaling.
/// </summary>
[TestFixture]
[TestOf(typeof(NumobSystem))]
public sealed class NumobBehaviourTest
{
    // A cow: Livestock, a wary herd animal with no gun or squad.
    private const string Livestock = "MobCow";

    // A hive xeno: no wound host, so a hit reaches the numob handlers as dealt.
    private const string Body = "MobXeno";

    [Test]
    public async Task WitnessInvestigatesWithoutLosingNewerContact()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 8, 8);
            var witness = NumobTestKit.Mob(em, NumobTestKit.Merc, NumobTestKit.Tile(map, 2, 2), awake: true);
            var ally = NumobTestKit.Mob(em, NumobTestKit.Merc, NumobTestKit.Tile(map, 3, 2));
            var senses = em.System<MobSensesSystem>();
            em.System<MobStateSystem>().ChangeMobState(ally, MobState.Dead);
            Assert.That(senses.TryGetAlert(witness, out var at, out var kind));
            Assert.That(kind, Is.EqualTo(MobAlertKind.Quiet));
            senses.Alert(witness, at, MobAlertKind.Contact);
            var board = em.GetComponent<HTNComponent>(witness).Blackboard;
            var pick = new MobPickInvestigateOperator();
            pick.Initialize(em.EntitySysManager);
            var (valid, effects) = pick.Plan(board, default).GetAwaiter().GetResult();
            Assert.That(valid);
            foreach (var (key, value) in effects!)
                board.SetValue(key, value);

            var newer = em.System<SharedTransformSystem>().ToMapCoordinates(NumobTestKit.Tile(map, 6, 2));
            senses.Alert(witness, newer, MobAlertKind.Contact);
            pick.Startup(board);
            Assert.That(senses.TryGetAlert(witness, out var current, out var strength));
            Assert.That(current, Is.EqualTo(newer));
            Assert.That(strength, Is.EqualTo(MobAlertKind.Contact));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A vanished contact cannot hide a live one between sight and the wary reaction.</summary>
    [Test]
    public async Task WaryMobSkipsDeletedContactBeforeCheckingLight()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 8, 8);
            var mob = NumobTestKit.Mob(em, "SojournMobTahca", NumobTestKit.Tile(map, 2, 2), awake: true);
            var senses = em.GetComponent<MobSensesComponent>(mob);
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            var near = NumobTestKit.Tile(map, 3, 2);
            var far = NumobTestKit.Tile(map, 4, 2);
            var gone = em.SpawnAttachedTo("MobHuman", near);
            var live = em.SpawnAttachedTo("MobHuman", far);
            senses.Known.Add(new MobKnownHostile { Uid = gone, Visible = true, Position = near, LastSeen = now, Distance = 1f });
            senses.Known.Add(new MobKnownHostile { Uid = live, Visible = true, Position = far, LastSeen = now, Distance = 2f });
            em.DeleteEntity(gone);

            em.GetComponent<MobWaryComponent>(mob).NextCheck = TimeSpan.Zero;
            em.System<MobWarySystem>().Update(0);
            Assert.That(senses.Threat, Is.EqualTo(live));
            Assert.That(em.System<MobSensesSystem>().Brightness(gone, senses.LightRange, now), Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TerritorialWarningExpiresAndTheOriginalIntruderCanEscape()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 8, 8);
            var mob = NumobTestKit.Mob(em, "SojournMobTahca", NumobTestKit.Tile(map, 2, 2), awake: true);
            var visitor = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 3, 2));
            var senses = em.GetComponent<MobSensesComponent>(mob);
            var wary = em.GetComponent<MobWaryComponent>(mob);
            var system = em.System<MobWarySystem>();
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            var intruder = new MobKnownHostile
            {
                Uid = visitor,
                Visible = true,
                Position = NumobTestKit.Tile(map, 3, 2),
                LastSeen = now,
                Distance = 1f,
            };
            senses.Known.Add(intruder);
            wary.NextCheck = TimeSpan.Zero;
            system.Update(0);
            Assert.That(wary.State, Is.EqualTo(MobWaryState.Uneasy));
            wary.StateSince -= wary.WarningTime;
            wary.NextCheck = TimeSpan.Zero;
            system.Update(0);
            Assert.That(wary.State, Is.EqualTo(MobWaryState.Fight));
            intruder.Visible = false;
            intruder.LastSeen -= wary.HoldTime + TimeSpan.FromSeconds(1);
            wary.StateSince = intruder.LastSeen;
            senses.Known.Add(new MobKnownHostile
            {
                Uid = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 4, 2)),
                Visible = true,
                Position = NumobTestKit.Tile(map, 4, 2),
                LastSeen = now,
                Distance = 2,
            });
            wary.NextCheck = TimeSpan.Zero;
            system.Update(0);
            Assert.That(wary.State, Is.EqualTo(MobWaryState.Hold));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A startled wary mob flees, holds once far from its threat, then calms and drops the threat.</summary>
    [Test]
    public async Task WaryStartleFleesThenCalmsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid cow = default;
        MobWaryComponent wary = default!;
        MobSensesComponent senses = default!;

        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitAssertion(() =>
            {
                NumobTestKit.Floor(pair, map, 20, 5);
                cow = NumobTestKit.Mob(entMan, Livestock, NumobTestKit.Tile(map, 1, 2), awake: true);
                var human = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 18, 2));
                senses = entMan.EnsureComponent<MobSensesComponent>(cow);
                wary = entMan.EnsureComponent<MobWaryComponent>(cow);
                wary.Reaction = MobWaryReaction.Flee;
                wary.RunDistance = 10f;
                wary.HoldTime = TimeSpan.FromSeconds(1);

                var system = entMan.System<MobWarySystem>();
                var at = entMan.System<SharedTransformSystem>().GetMapCoordinates(human);
                system.Startle((cow, wary), human, at, true, false);
                Assert.Multiple(() =>
                {
                    Assert.That(wary.State, Is.EqualTo(MobWaryState.Flee), "a startled wary mob did not flee");
                    Assert.That(system.IsFleeing(cow), Is.True);
                    Assert.That(senses.Threat, Is.EqualTo(human), "the startle did not make the human the threat");
                    Assert.That(Count(entMan, cow, MobDecisionKind.Wary), Is.EqualTo(1), "the flight was not logged");
                });
            });

            // Further than its run distance from the threat it holds, and after its hold time it calms.
            await pair.RunSeconds(2.5f);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(wary.State, Is.EqualTo(MobWaryState.Calm), "the wary mob never calmed down");
                    Assert.That(senses.ThreatUntil, Is.EqualTo(TimeSpan.Zero), "calming down kept the threat");
                    Assert.That(Count(entMan, cow, MobDecisionKind.Wary), Is.GreaterThanOrEqualTo(3),
                        "flee, hold and calm were not all logged");
                });
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A dormant mob wakes after its delay once it sees a hostile, and sleeps again after a quiet spell at home.</summary>
    [Test]
    public async Task DormantWakesAndSleepsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        EntityUid mob = default;
        MobDormantComponent dormant = default!;

        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitAssertion(() =>
            {
                NumobTestKit.Floor(pair, map, 12, 5);
                mob = NumobTestKit.Mob(entMan, Livestock, NumobTestKit.Tile(map, 1, 2), awake: true);
                var human = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 8, 2));
                dormant = entMan.EnsureComponent<MobDormantComponent>(mob);
                dormant.WakeDelay = TimeSpan.FromSeconds(0.5);
                // Long while it wakes, so the quiet that follows doesn't put it back to sleep before the check.
                dormant.ResetAfter = TimeSpan.FromSeconds(30);
                Assert.That(entMan.System<MobDormantSystem>().IsDormant(mob), Is.True, "Precondition: the mob starts dormant.");

                NumobTestKit.Freeze(entMan, timing, mob, human);
            });

            await pair.RunSeconds(1.5f);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.System<MobDormantSystem>().IsDormant(mob), Is.False, "a dormant mob that saw a hostile stayed dormant");
                    Assert.That(dormant.Awake, Is.True);
                    Assert.That(Count(entMan, mob, MobDecisionKind.Dormant), Is.EqualTo(1), "the wake was not logged once");
                    Assert.That(Last(entMan, mob, MobDecisionKind.Dormant).Score, Is.EqualTo((float) MobDormantWake.Seen), "the wake was not put down to sight");
                });

                var senses = entMan.GetComponent<MobSensesComponent>(mob);
                senses.Hostile = null;
                senses.HostileVisible = false;
                senses.ThreatUntil = TimeSpan.Zero;
                senses.AlertUntil = TimeSpan.Zero;
                dormant.ResetAfter = TimeSpan.FromSeconds(0.5);
            });

            await pair.RunSeconds(1.5f);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.System<MobDormantSystem>().IsDormant(mob), Is.True, "the mob stayed awake after a quiet spell at home");
                    Assert.That(dormant.Awake, Is.False);
                    Assert.That(dormant.WakeAt, Is.EqualTo(TimeSpan.Zero), "the old wake time was kept");
                });
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A lurking mob keeps out of sight of a hostile in notice range and commits when it is close, hurt or has allies.</summary>
    [Test]
    public async Task LurkCommitsWhenCloseHurtOrJoinedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 12, 12);
            var lurks = entMan.System<MobLurkSystem>();

            // Each lurker on its own row, far from the others' hostiles so no group member stands near them.
            (EntityUid Mob, EntityUid Hostile, MobLurkComponent Lurk) Lurker(int row)
            {
                var mob = NumobTestKit.Mob(entMan, Body, NumobTestKit.Tile(map, 1, row));
                var hostile = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 9, row));
                var lurk = entMan.EnsureComponent<MobLurkComponent>(mob);
                lurk.Range = 5f;
                lurk.Notice = 12f;
                lurk.Patience = TimeSpan.FromSeconds(20);
                lurk.MaxAllies = 0;
                lurk.LetPass = false;
                lurk.Group = false;
                NumobTestKit.Freeze(entMan, timing, mob, hostile);
                Assert.That(lurks.Reassess(mob), Is.True, "a lone mob with a hostile in notice range did not lurk");
                Assert.That(lurk.Aware, Is.True);
                return (mob, hostile, lurk);
            }

            var close = Lurker(1);
            var hurt = Lurker(5);
            var joined = Lurker(10);

            entMan.System<SharedTransformSystem>().SetCoordinates(close.Hostile, NumobTestKit.Tile(map, 4, 1));
            NumobTestKit.Freeze(entMan, timing, close.Mob, close.Hostile);
            close.Lurk.NextCheck = TimeSpan.Zero;

            var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } };
            entMan.System<DamageableSystem>().TryChangeDamage(hurt.Mob, hit, ignoreResistances: true, origin: hurt.Hostile);
            hurt.Lurk.NextCheck = TimeSpan.Zero;

            entMan.GetComponent<MobSensesComponent>(joined.Mob).Allies = 1;
            joined.Lurk.NextCheck = TimeSpan.Zero;

            Assert.Multiple(() =>
            {
                foreach (var (lurker, reason) in new[]
                         {
                             (close, MobLurkCommit.Close),
                             (hurt, MobLurkCommit.Hurt),
                             (joined, MobLurkCommit.Allies),
                         })
                {
                    Assert.That(lurks.Reassess(lurker.Mob), Is.False, $"the lurker kept lurking ({reason})");
                    Assert.That(lurker.Lurk.Committed, Is.True, $"the lurker did not commit ({reason})");
                    Assert.That(Count(entMan, lurker.Mob, MobDecisionKind.Lurk), Is.EqualTo(1), $"the commit was not logged once ({reason})");
                    Assert.That(Last(entMan, lurker.Mob, MobDecisionKind.Lurk).Score, Is.EqualTo((float) reason), "the commit was logged with another reason");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A pack mob shadows its hostile from a slot alone, and commits once a packmate on the same hostile commits.</summary>
    [Test]
    public async Task PackShadowsThenCommitsWithItsPackTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 16, 10);
            var packs = entMan.System<MobPackSystem>();
            var hostile = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 8, 5));
            var shadow = NumobTestKit.Mob(entMan, Body, NumobTestKit.Tile(map, 2, 5));
            var rusher = NumobTestKit.Mob(entMan, Body, NumobTestKit.Tile(map, 14, 5));
            var shadowPack = entMan.EnsureComponent<MobPackComponent>(shadow);
            var rusherPack = entMan.EnsureComponent<MobPackComponent>(rusher);
            Assert.That(entMan.System<MobGroupSystem>().SameGroup(shadow, rusher), Is.True, "Precondition: the two are one group.");
            NumobTestKit.Freeze(entMan, timing, shadow, hostile);
            NumobTestKit.Freeze(entMan, timing, rusher, hostile);

            Assert.Multiple(() =>
            {
                Assert.That(packs.Reassess(shadow), Is.True, "a pack mob alone at range did not shadow");
                Assert.That(shadowPack.Target, Is.EqualTo(hostile));
                Assert.That(shadowPack.Slot.IsValid(entMan), Is.True, "the shadowing mob got no slot");
                Assert.That(Count(entMan, shadow, MobDecisionKind.Pack), Is.Zero);
            });

            // The other closes in past its commit range and commits; the first follows.
            entMan.GetComponent<MobSensesComponent>(rusher).HostileDistance = rusherPack.CommitRange / 2f;
            Assert.That(packs.Reassess(rusher), Is.False, "a pack mob within its commit range kept shadowing");
            Assert.That(Last(entMan, rusher, MobDecisionKind.Pack).Score, Is.EqualTo((float) MobPackCommit.Close));

            shadowPack.NextCheck = TimeSpan.Zero;
            Assert.Multiple(() =>
            {
                Assert.That(packs.Reassess(shadow), Is.False, "the pack mob kept shadowing after its packmate committed");
                Assert.That(shadowPack.Committed, Is.True);
                Assert.That(Last(entMan, shadow, MobDecisionKind.Pack).Score, Is.EqualTo((float) MobPackCommit.Ally), "the commit was not put down to the packmate");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The group registry tracks a mob while it has any of pack, herd or lurk, and drops it when the last goes.</summary>
    [Test]
    public async Task GroupRegistryTracksPackHerdAndLurkTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 4, 4);
            var groups = entMan.System<MobGroupSystem>();
            var mob = entMan.SpawnAttachedTo(null, NumobTestKit.Tile(map, 1, 1));
            entMan.System<NpcFactionSystem>().AddFaction(mob, "Syndicate");
            Assert.That(groups.TryGetKey(mob, out var key), Is.True, "Precondition: a mob in a faction resolves to a group.");
            Assert.That(groups.Members(key), Does.Not.Contain(mob), "Precondition: nothing tracks the mob yet.");

            entMan.EnsureComponent<MobPackComponent>(mob);
            Assert.That(groups.Members(key), Does.Contain(mob), "a pack mob is not tracked");
            entMan.EnsureComponent<MobHerdComponent>(mob);
            entMan.EnsureComponent<MobLurkComponent>(mob);

            entMan.RemoveComponent<MobPackComponent>(mob);
            entMan.RemoveComponent<MobHerdComponent>(mob);
            Assert.That(groups.Members(key), Does.Contain(mob), "the mob was dropped while lurk still tracks it");
            Assert.That(groups.Members(key), Has.Exactly(1).EqualTo(mob), "the mob is listed more than once");

            entMan.RemoveComponent<MobLurkComponent>(mob);
            Assert.That(groups.Members(key), Does.Not.Contain(mob), "the mob stayed tracked with none of pack, herd or lurk");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A hostile lost from a point the mob sees empty is logged lost, and a search there gives one searcher and one holder.</summary>
    [Test]
    public async Task LostHostileStartsSharedSearchTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 12, 5);
            var sensesSystem = entMan.System<MobSensesSystem>();
            var searches = entMan.System<MobSearchSystem>();
            var ai = entMan.System<NumobSystem>();
            var first = NumobTestKit.Mob(entMan, Body, NumobTestKit.Tile(map, 2, 2));
            var second = NumobTestKit.Mob(entMan, Body, NumobTestKit.Tile(map, 3, 2));
            // Off the grid and out of any sight range, so only the report places it.
            var hostile = entMan.Spawn("MobHuman", new Robust.Shared.Map.MapCoordinates(new System.Numerics.Vector2(60f, 0f), map.MapId));

            // Placed long enough ago on an empty floor tile the mob sees.
            var senses = entMan.GetComponent<MobSensesComponent>(first);
            var now = timing.CurTime;
            sensesSystem.Report(first, hostile, NumobTestKit.Tile(map, 8, 2), now - senses.Intuition - TimeSpan.FromSeconds(2));
            senses.Hostile = hostile;
            sensesSystem.Refresh(first, senses);

            Assert.Multiple(() =>
            {
                Assert.That(senses.Known.Exists(k => k.Uid == hostile), Is.False, "a hostile placed where the mob sees nobody is still known");
                Assert.That(senses.Hostile, Is.Null);
                Assert.That(Count(entMan, first, MobDecisionKind.Lost), Is.EqualTo(1), "losing its hostile was not logged");
                Assert.That(senses.LostAt, Is.EqualTo(now), "the loss was not noted");
                Assert.That(sensesSystem.TryGetAlert(first, out _, out var kind), Is.True, "losing its hostile gave no alert");
                Assert.That(kind, Is.EqualTo(MobAlertKind.Quiet));
            });

            var lost = ai.ToMap(senses.LostPosition);
            var firstSearch = entMan.EnsureComponent<MobSearchComponent>(first);
            var secondSearch = entMan.EnsureComponent<MobSearchComponent>(second);
            firstSearch.SearchersQuiet = 1;
            secondSearch.SearchersQuiet = 1;
            searches.Join((first, firstSearch), lost, false);
            searches.Join((second, secondSearch), lost, false);

            Assert.Multiple(() =>
            {
                Assert.That(firstSearch.Search, Is.Not.Zero, "the mob started no search");
                Assert.That(secondSearch.Search, Is.EqualTo(firstSearch.Search), "an ally near the same spot started its own search");
                Assert.That(firstSearch.Role, Is.EqualTo(MobSearchRole.Search));
                Assert.That(secondSearch.Role, Is.EqualTo(MobSearchRole.Hold), "a quiet search took more searchers than it wants");
                Assert.That(searches.TryGetSearch((first, firstSearch), out var state), Is.True);
                Assert.That(state!.Members, Is.EquivalentTo(new[] { first, second }));
                Assert.That(Count(entMan, first, MobDecisionKind.SearchJoin), Is.EqualTo(1));
                Assert.That(Count(entMan, second, MobDecisionKind.HoldJoin), Is.EqualTo(1));
            });

            searches.End((first, firstSearch));
            Assert.Multiple(() =>
            {
                Assert.That(firstSearch.Search, Is.Zero, "ending the search left the mob in it");
                Assert.That(firstSearch.Role, Is.EqualTo(MobSearchRole.None));
                Assert.That(Count(entMan, first, MobDecisionKind.SearchEnd), Is.EqualTo(1));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Only an awake mob barks; its own cooldown holds all but urgent kinds, and a kind once spoken holds its side.</summary>
    [Test]
    public async Task BarkCooldownsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 12, 5);
            var barks = entMan.System<MobBarkSystem>();

            MobBarkComponent Barker(EntityUid mob)
            {
                var bark = entMan.EnsureComponent<MobBarkComponent>(mob);
                bark.Sets = new List<string> { "soldier" };
                bark.Events.Clear();
                bark.HearRange = 0f;
                bark.AreaRange = 15f;
                bark.AreaGap = TimeSpan.Zero;
                return bark;
            }

            var asleep = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 1, 4));
            var first = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 1, 1), awake: true);
            var second = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 10, 1), awake: true);
            Barker(asleep);
            var bark = Barker(first);
            Barker(second);

            Assert.That(barks.TryBark(asleep, MobBarkKind.Contact), Is.False, "a sleeping mob barked");
            Assert.That(barks.TryBark(first, MobBarkKind.Contact), Is.True, "an awake mob with lines did not bark");
            Assert.That(bark.NextBark, Is.GreaterThan(timing.CurTime), "barking started no cooldown");
            Assert.That(barks.TryBark(first, MobBarkKind.Lost), Is.False, "the mob barked again inside its cooldown");

            bark.Events[MobBarkKind.Lost] = new MobBarkEvent { Priority = 3 };
            Assert.That(barks.TryBark(first, MobBarkKind.Lost), Is.True, "an urgent kind waited for the mob's cooldown");

            Assert.That(barks.TryBark(second, MobBarkKind.Contact), Is.False, "a kind just spoken on the grid was spoken again");
            Assert.That(barks.TryBark(second, MobBarkKind.Hit), Is.True, "another mob could not bark another kind");

            // A kind spoken holds only the speaker's own side: the other side on the grid still calls it.
            var other = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 6, 3), awake: true);
            Barker(other);
            var factions = entMan.System<NpcFactionSystem>();
            factions.ClearFactions(other, false);
            factions.AddFaction(other, "Syndicate");
            entMan.System<MobGroupSystem>().Refresh(other);
            Assert.That(entMan.System<MobGroupSystem>().SameGroup(first, other), Is.False, "Precondition: the two sides are one group.");
            Assert.That(barks.TryBark(other, MobBarkKind.Contact), Is.True, "one side's bark silenced the other side's");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A mob with difficulty 2 notices twice as fast and remembers twice as long as the same mob at difficulty 1.</summary>
    [Test]
    public async Task DifficultyScalesTraitValuesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 6, 3);
            var normal = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 1, 1));

            // The difficulty goes on before numob takes the mob, as on a mob spawned with it.
            var hard = entMan.SpawnAttachedTo(NumobTestKit.Merc, NumobTestKit.Tile(map, 4, 1));
            entMan.AddComponent<MobDifficultyComponent>(hard).Difficulty = 2f;
            Assert.That(entMan.EnsureComponent<NumobComponent>(hard).Live, Is.True, "Precondition: the hard mob runs numob.");

            var plain = entMan.GetComponent<MobSensesComponent>(normal);
            var scaled = entMan.GetComponent<MobSensesComponent>(hard);
            Assert.Multiple(() =>
            {
                Assert.That(scaled.NoticeNear, Is.EqualTo(plain.NoticeNear / 2f).Within(0.0001f), "notice time was not halved");
                Assert.That(scaled.NoticeFar, Is.EqualTo(plain.NoticeFar / 2f).Within(0.0001f));
                Assert.That(scaled.HostileMemory.TotalSeconds, Is.EqualTo(plain.HostileMemory.TotalSeconds * 2).Within(0.001),
                    "hostile memory was not doubled");
                if (entMan.TryGetComponent<MobMoraleComponent>(normal, out var plainMorale)
                    && entMan.TryGetComponent<MobMoraleComponent>(hard, out var scaledMorale))
                    Assert.That(scaledMorale.FleeBelow, Is.EqualTo(plainMorale.FleeBelow / 2f).Within(0.0001f), "the flee level was not halved");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>How many times the mob logged the decision.</summary>
    private static int Count(IEntityManager entMan, EntityUid mob, MobDecisionKind kind)
    {
        return entMan.GetComponent<NumobComponent>(mob).Counts.GetValueOrDefault(kind.ToString());
    }

    /// <summary>The mob's latest logged decision of the kind, or an empty entry when its log holds none.</summary>
    private static MobDecision Last(IEntityManager entMan, EntityUid mob, MobDecisionKind kind)
    {
        var ai = entMan.GetComponent<NumobComponent>(mob);
        var name = kind.ToString();
        for (var i = 1; i <= ai.Log.Length; i++)
        {
            var entry = ai.Log[(ai.LogNext + ai.Log.Length - i) % ai.Log.Length];
            if (entry.Kind == name)
                return entry;
        }

        return default;
    }
}
