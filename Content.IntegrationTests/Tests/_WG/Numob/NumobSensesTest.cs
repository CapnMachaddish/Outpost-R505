using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN.Preconditions;
using Content.Shared._WG.CCVar;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared.Doors.Systems;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// Doors opened by a friend stay quiet, a squad member that strays far from its squad leaves it, and a target that
/// flickers out of sight for less than the visibility hold doesn't make the mob replan while a longer change does.
/// </summary>
[TestFixture]
[TestOf(typeof(MobSensesSystem))]
public sealed class NumobSensesTest
{
    // An NF mercenary, converted to the Mercenaries family: senses and a squad from the Soldier trait.
    private const string Mob = "MobMercenarySoldierPistol";
    private const string Door = "MetalDoor";

    /// <summary>A plan can run after a hostile disappears but before the next sense pass.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task DeletedHostileIsNotVisible(bool inSight)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var mob = NumobTestKit.Mob(em, Mob, map.GridCoords);
            var target = em.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(Vector2.UnitX));
            var senses = em.GetComponent<MobSensesComponent>(mob);
            senses.Hostile = target;
            senses.HostileVisible = inSight;
            var board = em.GetComponent<HTNComponent>(mob).Blackboard;
            var visible = new MobTargetVisiblePrecondition { Within = 2f };
            visible.Initialize(em.EntitySysManager);
            Assert.That(visible.IsMet(board), Is.True);

            em.DeleteEntity(target);
            Assert.That(visible.IsMet(board), Is.False);
            visible.Invert = true;
            Assert.That(visible.IsMet(board), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FriendlyDoorIsQuietTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var doors = entMan.System<SharedDoorSystem>();
            var senses = entMan.System<MobSensesSystem>();

            var listener = Spawn(entMan, Mob, map.GridCoords, new Vector2(4f, 0f));
            Spawn(entMan, Mob, map.GridCoords, new Vector2(1f, 0f));
            var friendDoor = entMan.SpawnAttachedTo(Door, map.GridCoords);
            var lonelyDoor = entMan.SpawnAttachedTo(Door, map.GridCoords.Offset(new Vector2(8f, 0f)));

            doors.StartOpening(friendDoor);
            Assert.That(senses.TryGetAlert(listener, out _, out _), Is.False,
                "a door opened next to a squad mate alerted the mob");

            doors.StartOpening(lonelyDoor);
            Assert.That(senses.TryGetAlert(listener, out _, out var kind), Is.True,
                "a door opened with no one near it did not alert the mob");
            Assert.That(kind, Is.EqualTo(MobAlertKind.Quiet));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StrayMemberLeavesSquadTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var cfg = pair.Server.CfgMan;
        var previous = cfg.GetCVar(NumobCVars.NumobIdleMode);
        try
        {
            await pair.Server.WaitPost(() => cfg.SetCVar(NumobCVars.NumobIdleMode, "lowpower"));
            await CheckStrayMember(pair);
        }
        finally
        {
            await pair.Server.WaitPost(() => cfg.SetCVar(NumobCVars.NumobIdleMode, previous));
        }

        await pair.CleanReturnAsync();
    }

    private static async Task CheckStrayMember(TestPair pair)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid lead = default;
        EntityUid stray = default;

        await server.WaitPost(() =>
        {
            // Keep both members on the same grid, with no autonomous walk back to the squad.
            NumobTestKit.Floor(pair, map, 64, 3, gravity: true);
            lead = NumobTestKit.Mob(server.EntMan, Mob, NumobTestKit.Tile(map, 1, 1), awake: true);
            stray = NumobTestKit.Mob(server.EntMan, Mob, NumobTestKit.Tile(map, 2, 1), awake: true);
        });

        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            var squads = server.EntMan.System<MobSquadSystem>();
            Assert.That(squads.TryGetGroup(lead, out var group), Is.True, "the mob joined no squad");
            Assert.That(group!.Members, Does.Contain(stray), "two mobs side by side are in different squads");

            // Past twice the squad range from the first member.
            var range = server.EntMan.GetComponent<MobSquadComponent>(lead).SquadRange;
            var far = group.Members[0] == lead ? stray : lead;
            server.EntMan.System<SharedTransformSystem>()
                .SetCoordinates(far, NumobTestKit.Tile(map, (int) (range * 2f) + 10, 1));
        });

        // A low-energy squad can skip a split pass. The stray joins on the pass after the split.
        var registry = server.System<MobSquadSystem>();
        for (var second = 0; second < 8; second++)
        {
            await pair.RunSeconds(1);
            if (registry.TryGetGroup(lead, out var first) && registry.TryGetGroup(stray, out var secondGroup)
                && first != secondGroup)
                break;
        }
        await server.WaitAssertion(() =>
        {
            var squads = server.EntMan.System<MobSquadSystem>();
            Assert.That(squads.TryGetGroup(lead, out var group), Is.True, "the mob lost its squad");
            Assert.That(group!.Members, Does.Not.Contain(stray), "the mob that strayed is still in the squad");
            Assert.That(squads.TryGetGroup(stray, out _), Is.True, "the mob that strayed joined no squad where it is");
        });
    }

    [Test]
    public async Task VisibilityHoldGatesRethinkTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mob = default, hostile = default, wall = default;
        MobSensesComponent comp = default!;

        // Senses the mob now, as its update would; asleep, nothing else senses it or takes its replan.
        async Task<bool> Look()
        {
            var rethink = false;
            await server.WaitPost(() =>
            {
                entMan.System<MobSensesSystem>().Refresh(mob, comp);
                // Only the explicit samples in this test should update the visibility timer.
                comp.NextSense = TimeSpan.MaxValue;
                rethink = comp.Rethink;
            });
            return rethink;
        }

        async Task Hide(bool hidden)
        {
            await server.WaitPost(() =>
            {
                if (hidden)
                    wall = entMan.SpawnAttachedTo("WallSolid", NumobTestKit.Tile(map, 5, 2));
                else
                    entMan.DeleteEntity(wall);
            });
            // Let the cached sight ray expire before sampling the changed wall.
            await pair.RunSeconds(0.18f);
        }

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 12, 5);
            mob = NumobTestKit.Mob(entMan, Mob, NumobTestKit.Tile(map, 1, 2));
            // The sleep pass wakes a mob with a hostile, which then takes the replan this test looks for.
            entMan.GetComponent<HTNComponent>(mob).SleepPlayerCheckRangeOverride = NPCSystem.ManualSleepRange;
            hostile = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 8, 2));
            var factions = entMan.System<NpcFactionSystem>();
            factions.ClearFactions(mob);
            factions.AddFaction(mob, "Syndicate");
            factions.ClearFactions(hostile);
            factions.AddFaction(hostile, "NanoTrasen");

            comp = entMan.GetComponent<MobSensesComponent>(mob);
            entMan.System<MobSensesSystem>().RecordThreat((mob, comp), hostile);
        });

        Assert.That(await Look(), Is.True, "a new target did not replan at once");
        Assert.That(comp.HostileVisible, Is.True, "Precondition: the target is in sight.");
        MobSensesSystem.MarkPlanned(comp);

        await Hide(true);
        Assert.That(await Look(), Is.False, "the target going out of sight replanned before the hold");
        Assert.That(comp.HostileVisible, Is.False, "Precondition: the wall hides the target.");
        await pair.RunSeconds(0.1f);
        await Hide(false);
        Assert.That(await Look(), Is.False, "a flicker shorter than the hold replanned");
        Assert.That(comp.VisibilityChangedAt, Is.EqualTo(TimeSpan.Zero), "the flicker's start was kept after it ended");

        await Hide(true);
        Assert.That(await Look(), Is.False);
        await pair.RunSeconds((float) comp.VisibilityHold.TotalSeconds + 0.2f);
        var replanned = await Look();
        Assert.That(replanned, Is.True, $"the target out of sight past the hold did not replan: hostile {comp.Hostile} of {hostile}, "
            + $"visible {comp.HostileVisible}, planned visible {comp.PlannedVisible}, changed at {comp.VisibilityChangedAt}, "
            + $"awake {entMan.HasComponent<Content.Shared.NPC.ActiveNPCComponent>(mob)}, "
            + $"mob at {entMan.GetComponent<TransformComponent>(mob).LocalPosition}, "
            + $"target at {entMan.GetComponent<TransformComponent>(hostile).LocalPosition}");

        await pair.CleanReturnAsync();
    }

    /// <summary>Spawns a converted, awake mob at an offset from the coordinates.</summary>
    private static EntityUid Spawn(IEntityManager entMan, string proto, EntityCoordinates at, Vector2 offset)
    {
        var mob = entMan.SpawnAttachedTo(proto, at.Offset(offset));
        var ai = entMan.EnsureComponent<NumobComponent>(mob);
        Assert.That(ai.Live, Is.True, "the mob did not activate");
        entMan.System<NPCSystem>().WakeNPC(mob);
        return mob;
    }
}
