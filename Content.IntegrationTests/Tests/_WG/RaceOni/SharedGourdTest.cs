#nullable enable
using Content.IntegrationTests.Tests._WG.RaceCanine;
using Content.Server._WG.RaceOni.SharedGourd;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Shared._DV.Weapons.Ranged.Components;
using Content.Shared._WG.DownedFriend;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.SharedGourd;
using Content.Shared._WG.Wolfmed.Reagents;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>Gourd sake dulls a drunk Oni's pain as much as a pill and never on top of one, and those who drink together feel each other fall.</summary>
[TestFixture]
[TestOf(typeof(WGSharedGourdSystem))]
public sealed class SharedGourdTest
{
    [Test]
    public async Task SakeAgesInTheGourd()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGSharedGourdSystem>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        EntityUid gourd = default;
        await server.WaitPost(() => gourd = entMan.SpawnAttachedTo("WGOniGourd", OniTestFloor.At(map, 0)));
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<WGSakeGourdComponent>(gourd);
            Assert.That(solutions.TryGetSolution(gourd, comp.Solution, out var solution, out var drink), Is.True);
            Assert.That(drink!.GetTotalPrototypeQuantity("WGGourdSake").Float(), Is.EqualTo(100f).Within(0.1f));
            Assert.That(comp.Age, Is.GreaterThan(1f));
            Assert.That(system.Stage(comp), Is.Zero);
            comp.Age = 4000f;
            Assert.That(system.Stage(comp), Is.EqualTo(2));

            // Half of it gone, then filled up with young sake: half as old.
            solutions.SplitSolution(solution!.Value, 50);
            Assert.That(comp.Age, Is.EqualTo(4000f));
            solutions.TryAddReagent(solution.Value, "Sake", 50);
            Assert.That(comp.Age, Is.EqualTo(2000f).Within(1f));
            Assert.That(drink.GetTotalPrototypeQuantity("Sake").Float(), Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DrunkOnSakeCountsAsOnePill()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var alcohol = server.System<WGAlcoholSystem>();
        var relief = server.System<WolfmedPainReliefSystem>();
        var melee = server.System<WGMeleeCombatSystem>();

        EntityUid oni = default, sober = default;
        var swing = 0f;
        float Relief(EntityUid uid) => entMan.TryGetComponent<WolfmedPainReliefComponent>(uid, out var comp) ? comp.Relief : 0f;
        float Spread() => entMan.GetComponent<PlayerAccuracyModifierComponent>(oni).SpreadMultiplier;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            sober = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 2));
            swing = melee.Stat(oni, oni, WGMeleeStat.LightStaminaCost);

            // The one drank from a gourd, the other as much of something else.
            var ev = new WGGourdSakeEvent();
            entMan.EventBus.RaiseLocalEvent(oni, ref ev);
            alcohol.HoldDrunkenness(sober, 200f, false);
        });
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(Relief(oni), Is.Zero, "one sip was enough");
            var ev = new WGGourdSakeEvent();
            entMan.EventBus.RaiseLocalEvent(oni, ref ev);
            alcohol.HoldDrunkenness(oni, 200f, false);
        });
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Relief(oni), Is.EqualTo(20f).Within(0.01f));
                Assert.That(Relief(sober), Is.Zero, "any drink will do");
                Assert.That(Spread(), Is.EqualTo(8f));
                Assert.That(melee.Stat(oni, oni, WGMeleeStat.LightStaminaCost), Is.EqualTo(swing * 1.25f).Within(0.01f));
            });

            relief.AddDose(oni, "WGWolfmedAnalgesic", WolfmedPainReliefTier.Weak, 20f, TimeSpan.FromSeconds(30), 0f);
            Assert.That(Relief(oni), Is.EqualTo(20f).Within(0.01f), "a pill on top added up");
        });
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(Relief(oni), Is.EqualTo(20f).Within(0.01f));
            Assert.That(entMan.GetComponent<WolfmedPainReliefComponent>(oni).Ends, Is.GreaterThan(server.Timing.CurTime + TimeSpan.FromSeconds(20)),
                "the sake cut the pill short");
            alcohol.Sober(oni);
        });
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGSakeStateComponent>(oni).Hungover, Is.True);
            Assert.That(melee.Stat(oni, oni, WGMeleeStat.BreathRegen), Is.Zero, "caught their breath with a sore head");
            Assert.That(Spread(), Is.EqualTo(4f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ThoseWhoDrankTogetherFeelEachOtherFall()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGSharedGourdSystem>();

        EntityUid oni = default, guest = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            guest = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
        });
        await CanineTestPlayers.Play(pair, oni, guest);
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var host = (oni, entMan.GetComponent<WGSakeHostComponent>(oni));
            Assert.That(host.Item2.ShareTime, Is.EqualTo(TimeSpan.FromMinutes(1)));
            Assert.That(host.Item2.BondTime, Is.EqualTo(TimeSpan.FromMinutes(30)));
            host.Item2.ShareTime = TimeSpan.FromSeconds(3);
            host.Item2.BondTime = TimeSpan.FromSeconds(6);
            Assert.That(system.TryPour(host, guest), Is.False, "poured from nothing");
            var gourd = entMan.SpawnAttachedTo("WGOniGourd", OniTestFloor.At(map, 0));
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(oni, gourd, checkActionBlocker: false, animate: false), Is.True);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
            Assert.That(system.TryPour((oni, entMan.GetComponent<WGSakeHostComponent>(oni)), guest), Is.True));
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGDrankTogetherComponent>(oni), Is.False, "too fast"));
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGDownedFriendSenseComponent>(oni).Friends, Does.ContainKey(guest));
            Assert.That(entMan.GetComponent<WGDownedFriendSenseComponent>(guest).Friends, Does.ContainKey(oni));
            server.System<MobStateSystem>().ChangeMobState(guest, MobState.Dead);
        });
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<WGDownedFriendSenseComponent>(oni).Felt, Is.EqualTo(guest), "never felt them fall"));
        await pair.RunSeconds(6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGDrankTogetherComponent>(oni), Is.False, "it never wore off");
            Assert.That(entMan.HasComponent<WGDownedFriendSenseComponent>(oni), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
