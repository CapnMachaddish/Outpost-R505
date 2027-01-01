using System.Linq;
using Content.Server._WG.Numob;
using Content.Server.GameTicking;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.Zombies;
using Content.Shared._WG.CCVar;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// <c>wg.npc.numob</c> is read as a mob spawns, a death keeps the traits but drops the fight, zombifying on death and a
/// faction change move the mob to its new family.
/// </summary>
[TestFixture]
[TestOf(typeof(NumobSystem))]
public sealed class NumobLifecycleTest
{
    // An NF mercenary: its blackboard sets NavInteract, and the Humanoid trait adds MobDoorUse it lacks.
    private const string Mob = "MobMercenarySoldierPistol";

    [Test]
    public async Task ReservationsEndAcrossTwoRounds()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var errands = server.System<MobErrandSystem>();
        var ticker = server.System<GameTicker>();
        for (var round = 0; round < 2; round++)
        {
            var map = await pair.CreateTestMap();
            EntityUid worker = default, post = default;
            await server.WaitAssertion(() =>
            {
                worker = em.SpawnAttachedTo("WGMobCivilian", map.GridCoords);
                post = em.SpawnAttachedTo("WGCivilianDesk", map.GridCoords);
                Assert.That(errands.TryClaim(worker, post, MobClaimPurpose.Workplace));
                errands.Reject(worker, post, TimeSpan.FromMinutes(1));
                Assert.That(errands.Rejected(worker, post));
                Assert.That(errands.Claimant(post), Is.EqualTo(worker));
            });

            await server.WaitPost(() => ticker.RestartRound());
            await pair.RunTicksSync(3);
            await server.WaitAssertion(() =>
            {
                Assert.That(em.EntityExists(worker), Is.False);
                Assert.That(errands.Claimant(post), Is.Null);
                Assert.That(errands.Rejected(worker, post), Is.False);
            });
        }
        await pair.CleanReturnAsync();
    }

    /// <summary>Queued conversion still runs for traders when ordinary mobs keep their original AI.</summary>
    [Test]
    public async Task OnlyAlwaysFamiliesConvertWithNumobOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var enabled = cfg.GetCVar(NumobCVars.NumobEnabled);
        EntityUid trader = default, cow = default;
        try
        {
            await server.WaitPost(() =>
            {
                cfg.SetCVar(NumobCVars.NumobEnabled, false);
                trader = server.EntMan.SpawnAttachedTo("WGTraderWanderer", map.GridCoords);
                cow = server.EntMan.SpawnAttachedTo("MobCow", map.GridCoords);
            });
            await pair.RunTicksSync(3);
            await server.WaitAssertion(() =>
            {
                Assert.That(server.EntMan.GetComponent<NumobComponent>(trader).ActiveFamily?.Id, Is.EqualTo("Traders"));
                Assert.That(server.EntMan.HasComponent<NumobComponent>(cow), Is.False);
            });
        }
        finally
        {
            await server.WaitPost(() => cfg.SetCVar(NumobCVars.NumobEnabled, enabled));
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SwitchIsReadAtSpawnTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var cfg = server.ResolveDependency<IConfigurationManager>();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var before = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            var beforeAi = entMan.AddComponent<NumobComponent>(before);
            Assert.That(beforeAi.Live, Is.True, "Precondition: the mob did not activate");

            cfg.SetCVar(NumobCVars.NumobEnabled, false);
            try
            {
                var mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
                var htn = entMan.GetComponent<HTNComponent>(mob);
                var root = htn.RootTask.Task;
                var ai = entMan.AddComponent<NumobComponent>(mob);
                Assert.Multiple(() =>
                {
                    Assert.That(ai.Live, Is.False, "a mob that spawned with numob off runs it");
                    Assert.That(ai.TraitsApplied, Is.False, "a mob that spawned with numob off got traits");
                    Assert.That(htn.RootTask.Task, Is.EqualTo(root), "a mob that spawned with numob off lost its root");
                    Assert.That(beforeAi.Live, Is.True, "turning numob off stopped a mob that spawned with it on");
                    Assert.That(entMan.GetComponent<HTNComponent>(before).RootTask.Task, Is.EqualTo(beforeAi.ActiveRoot?.Id),
                        "turning numob off swapped a running mob's root");
                });

                cfg.SetCVar(NumobCVars.NumobEnabled, true);
                Assert.Multiple(() =>
                {
                    Assert.That(ai.Live, Is.False, "turning numob on took a mob that spawned with it off");
                    Assert.That(htn.RootTask.Task, Is.EqualTo(root), "turning numob on swapped the root");
                });
            }
            finally
            {
                cfg.SetCVar(NumobCVars.NumobEnabled, true);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A dead mob keeps its traits and what they hold, so it rises as it fell, but drops its fight: what it knew of
    /// hostiles, its threat and its alert. It counts as live again once it rises.
    /// </summary>
    [Test]
    public async Task DeathKeepsTraitsAndDropsFightTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid mob = default;
        MobSensesComponent senses = default!;

        await server.WaitPost(() =>
        {
            var entMan = server.EntMan;
            mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            entMan.AddComponent<NumobComponent>(mob);
            senses = entMan.GetComponent<MobSensesComponent>(mob);
            var hostile = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var sensing = entMan.System<MobSensesSystem>();
            sensing.Report(mob, hostile, alert: true);
            Assert.That(senses.Known, Is.Not.Empty, "Precondition: the report made the hostile known");
            entMan.System<MobStateSystem>().ChangeMobState(mob, MobState.Dead);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var ai = entMan.GetComponent<NumobComponent>(mob);
            Assert.Multiple(() =>
            {
                Assert.That(ai.TraitsApplied, Is.True, "the dead mob lost its traits");
                Assert.That(entMan.HasComponent<MobDoorUseComponent>(mob), Is.True, "the dead mob lost a trait component");
                Assert.That(entMan.GetComponent<MobSensesComponent>(mob), Is.SameAs(senses), "the dead mob's senses were replaced");
                Assert.That(ai.Live, Is.False, "the dead mob counts as live");
                Assert.That(senses.Known, Is.Empty, "the dead mob kept its known hostiles");
                Assert.That(senses.Hostile, Is.Null, "the dead mob kept its hostile");
                Assert.That(senses.AlertUntil, Is.EqualTo(TimeSpan.Zero), "the dead mob kept its alert");
                AssertNavInteract(entMan.GetComponent<HTNComponent>(mob));
            });

            entMan.System<MobStateSystem>().ChangeMobState(mob, MobState.Alive);
            Assert.Multiple(() =>
            {
                Assert.That(ai.Live, Is.True, "the risen mob did not run numob again");
                Assert.That(ai.TraitsApplied, Is.True, "the risen mob has no traits");
                Assert.That(entMan.GetComponent<MobSensesComponent>(mob), Is.SameAs(senses), "the risen mob's senses were replaced");
                Assert.That(entMan.GetComponent<HTNComponent>(mob).RootTask.Task, Is.EqualTo(ai.ActiveRoot?.Id),
                    "the risen mob lost its root");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ZombifiedOnDeathStaysActiveTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid mob = default;

        await server.WaitPost(() =>
        {
            var entMan = server.EntMan;
            mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            entMan.AddComponent<NumobComponent>(mob);

            // Added after Numob, so its handler runs first and turns the mob alive inside the death event.
            entMan.EnsureComponent<ZombifyOnDeathComponent>(mob);
            entMan.System<MobStateSystem>().ChangeMobState(mob, MobState.Dead);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var ai = server.EntMan.GetComponent<NumobComponent>(mob);
            Assert.Multiple(() =>
            {
                Assert.That(server.EntMan.System<MobStateSystem>().IsAlive(mob), Is.True, "the mob did not zombify");
                Assert.That(ai.Live, Is.True, "the zombie was left inactive");
                Assert.That(ai.TraitsApplied, Is.True, "the zombie lost its traits");
                Assert.That(ai.ActiveFamily?.Id, Is.EqualTo("Zombies"), "the zombie kept its living family");
                Assert.That(server.EntMan.GetComponent<HTNComponent>(mob).RootTask.Task, Is.EqualTo(ai.ActiveRoot?.Id),
                    "the zombie kept the root zombifying gave it");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FactionChangeMovesFamilyTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var factions = entMan.System<NpcFactionSystem>();
            var families = entMan.System<MobFamilySystem>();
            var mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            var ai = entMan.AddComponent<NumobComponent>(mob);
            var family = ai.ActiveFamily;
            var original = entMan.GetComponent<NpcFactionMemberComponent>(mob).Factions.ToHashSet();
            Assert.That(family?.Id, Is.Not.EqualTo("Zombies"), "Precondition: the mercenary is no zombie");

            factions.ClearFactions(mob, false);
            factions.AddFaction(mob, "Zombie");
            families.Reresolve(mob);
            Assert.Multiple(() =>
            {
                Assert.That(ai.ActiveFamily?.Id, Is.EqualTo("Zombies"), "the mob kept its old family");
                Assert.That(ai.Live, Is.True, "the mob stopped running numob");
                Assert.That(entMan.HasComponent<MobDoorUseComponent>(mob), Is.False, "the old family's traits stayed");
            });

            factions.ClearFactions(mob, false);
            factions.AddFactions(mob, original);
            families.Reresolve(mob);
            Assert.Multiple(() =>
            {
                Assert.That(ai.ActiveFamily, Is.EqualTo(family), "the mob did not go back to its family");
                Assert.That(entMan.HasComponent<MobDoorUseComponent>(mob), Is.True, "its family's traits did not come back");
                Assert.That(entMan.GetComponent<HTNComponent>(mob).RootTask.Task, Is.EqualTo(ai.ActiveRoot?.Id),
                    "the root does not follow the family");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The mercenary's own NavInteract is still set.</summary>
    private static void AssertNavInteract(HTNComponent htn)
    {
        Assert.That(htn.Blackboard.ContainsKey(NPCBlackboard.NavInteract)
            && htn.Blackboard.GetValue<bool>(NPCBlackboard.NavInteract), Is.True,
            "the prototype's NavInteract was removed");
    }
}
