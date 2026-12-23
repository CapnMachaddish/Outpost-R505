using System.Numerics;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceHuman.LendAHand;
using Content.Shared._WG.RaceHuman.LendAHand;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceHuman;

/// <summary>A helper shortens one job of someone who agreed, stays busy meanwhile, and never takes it below half the normal time.</summary>
[TestFixture]
[TestOf(typeof(WGLendAHandSystem))]
public sealed class LendAHandTest
{
    private const string Alert = "WGLendAHandOffer";

    [Test]
    public void HelpStopsAtTheFloor()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SharedWGLendAHandSystem.GetHelp(1f, 0.65f, 0.5f), Is.EqualTo(0.65f).Within(0.001f));
            Assert.That(SharedWGLendAHandSystem.GetHelp(0.73f, 0.65f, 0.5f) * 0.73f, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(SharedWGLendAHandSystem.GetHelp(0.4f, 0.65f, 0.5f), Is.EqualTo(1f).Within(0.001f), "help made a quick job slower");
        });
    }

    [TestCase("MobReptilian", 0.65)]
    [TestCase("MobHuman", 0.6375)]
    public async Task HelpsOneJob(string race, double expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var lend = entMan.System<WGLendAHandSystem>();
        var ask = entMan.System<WGPlayerAskSystem>();
        var doAfter = entMan.System<SharedDoAfterSystem>();
        var blocker = entMan.System<ActionBlockerSystem>();

        EntityUid helper = default, worker = default;
        await server.WaitPost(() =>
        {
            helper = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            worker = entMan.SpawnAttachedTo(race, map.GridCoords.Offset(new Vector2(1f, 0f)));
            VacuumProof.Protect(entMan, helper);
            VacuumProof.Protect(entMan, worker);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(lend.TryOffer((helper, entMan.GetComponent<WGLendAHandComponent>(helper)), worker), Is.True);
            Assert.That(entMan.HasComponent<WGHelpedComponent>(worker), Is.False, "helped without asking");
            Assert.That(ask.TryAccept(worker, Alert), Is.True);
            Assert.That(entMan.HasComponent<WGHelpedComponent>(worker), Is.True);
            Assert.That(blocker.CanInteract(helper, worker), Is.False, "the helper can still act");

            // Not a job anyone can help with.
            var reload = new DoAfterArgs(entMan, worker, 0.5f, new AmmoFillDoAfterEvent(), worker);
            Assert.That(doAfter.TryStartDoAfter(reload), Is.True);
            Assert.That(entMan.GetComponent<WGHelpedComponent>(worker).Job, Is.Null, "helped with a reload");
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            var weld = new DoAfterArgs(entMan, worker, 1f, new WeldFinishedEvent(), worker);
            Assert.That(doAfter.TryStartDoAfter(weld), Is.True);
            Assert.That(weld.Delay.TotalSeconds, Is.EqualTo(expected).Within(0.005));
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGHelpedComponent>(worker), Is.False, "the help outlived the job");
            Assert.That(entMan.HasComponent<WGHelpingComponent>(helper), Is.False);
            Assert.That(blocker.CanInteract(helper, worker), Is.True, "the helper is still stuck");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LeavingSlowsTheRest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var doAfter = entMan.System<SharedDoAfterSystem>();

        EntityUid helper = default, worker = default;
        DoAfterArgs weld = null;
        await server.WaitPost(() =>
        {
            helper = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            worker = entMan.SpawnAttachedTo("MobReptilian", map.GridCoords.Offset(new Vector2(1f, 0f)));
            VacuumProof.Protect(entMan, helper);
            VacuumProof.Protect(entMan, worker);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<WGLendAHandSystem>().TryOffer((helper, entMan.GetComponent<WGLendAHandComponent>(helper)), worker), Is.True);
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(worker, Alert), Is.True);
            weld = new DoAfterArgs(entMan, worker, 10f, new WeldFinishedEvent(), worker);
            Assert.That(doAfter.TryStartDoAfter(weld), Is.True);
            Assert.That(weld.Delay.TotalSeconds, Is.EqualTo(6.5).Within(0.01));

            entMan.System<SharedTransformSystem>().SetCoordinates(helper, map.GridCoords.Offset(new Vector2(-4f, 0f)));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGHelpedComponent>(worker), Is.False, "helped from four tiles away");
            Assert.That(entMan.HasComponent<WGHelpingComponent>(helper), Is.False);
            Assert.That(weld.Delay.TotalSeconds, Is.GreaterThan(9.5), "the job kept the help it lost");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WorkerWalksAndHelperIsStopped()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var hands = entMan.System<SharedHandsSystem>();
        var transform = entMan.System<SharedTransformSystem>();

        EntityUid helper = default, worker = default, item = default;
        await server.WaitPost(() =>
        {
            helper = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            worker = entMan.SpawnAttachedTo("MobReptilian", map.GridCoords.Offset(new Vector2(1f, 0f)));
            item = entMan.SpawnAttachedTo("Crowbar", map.GridCoords);
            VacuumProof.Protect(entMan, helper);
            VacuumProof.Protect(entMan, worker);
        });
        await pair.RunTicksSync(5);

        await Offer();
        await server.WaitPost(() => transform.SetCoordinates(worker, map.GridCoords.Offset(new Vector2(0f, -1f))));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGHelpedComponent>(worker), Is.True, "a step in reach ended the help");
            transform.SetCoordinates(worker, map.GridCoords.Offset(new Vector2(0f, -5f)));
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGHelpedComponent>(worker), Is.False, "waited for someone who left");
            transform.SetCoordinates(worker, map.GridCoords.Offset(new Vector2(1f, 0f)));
            Assert.That(hands.TryPickup(helper, item), Is.True);
        });
        await pair.RunSeconds(1);

        await Offer();
        await server.WaitAssertion(() =>
        {
            var shove = new DisarmedEvent(helper, worker, 0f);
            entMan.EventBus.RaiseLocalEvent(helper, ref shove);
            Assert.That(hands.IsHolding(helper, item), Is.False, "helping kept the item from being knocked out");
            Assert.That(entMan.HasComponent<WGHelpedComponent>(worker), Is.False, "the help outlived a disarm");
        });
        await pair.RunSeconds(1);

        await Offer();
        await server.WaitAssertion(() =>
        {
            entMan.System<SharedGodmodeSystem>().DisableGodmode(helper);
            var hit = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 5);
            entMan.System<DamageableSystem>().TryChangeDamage(helper, hit, ignoreResistances: true);
            Assert.That(entMan.HasComponent<WGHelpedComponent>(worker), Is.False, "a hurt helper goes on");
        });

        await pair.CleanReturnAsync();
        return;

        async Task Offer()
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.System<WGLendAHandSystem>().TryOffer((helper, entMan.GetComponent<WGLendAHandComponent>(helper)), worker), Is.True);
                Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(worker, Alert), Is.True);
                Assert.That(entMan.HasComponent<WGHelpedComponent>(worker), Is.True);
            });
            await pair.RunTicksSync(2);
        }
    }
}
