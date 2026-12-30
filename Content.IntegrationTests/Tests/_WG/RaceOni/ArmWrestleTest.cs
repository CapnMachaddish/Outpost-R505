#nullable enable
using Content.IntegrationTests.Tests._WG.RaceCanine;
using Content.Server._WG.Cooking;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceOni.Challenge;
using Content.Shared._WG.RaceOni.Challenge;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>An Oni calls someone out, both play the same game, the better grip wins, and the loser is left alone for a while.</summary>
[TestFixture]
[TestOf(typeof(WGArmWrestleSystem))]
public sealed class ArmWrestleTest
{
    private const string Alert = "WGArmWrestleOffer";

    [Test]
    public async Task TheBetterGripWins()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGArmWrestleSystem>();
        var game = server.System<WGArmWrestlingSystem>();

        EntityUid oni = default, human = default, third = default;
        Entity<WGArmWrestlerComponent> Host() => (oni, entMan.GetComponent<WGArmWrestlerComponent>(oni));
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            human = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
            third = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, -1));
        });
        await CanineTestPlayers.Play(pair, oni, human, third);
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(Host().Comp.GameTime, Is.EqualTo(TimeSpan.FromSeconds(20)));
            Assert.That(Host().Comp.Stamina, Is.EqualTo(30f));
            Host().Comp.GameTime = TimeSpan.FromSeconds(6);
            Assert.That(system.TryChallenge(Host(), human), Is.True);
            Assert.That(system.TryChallenge(Host(), third), Is.False, "two challenges at once");
            Assert.That(entMan.HasComponent<WGArmWrestlingComponent>(human), Is.False, "played without a yes");
            Assert.That(server.System<WGPlayerAskSystem>().TryAccept(human, Alert), Is.True);
            Assert.That(entMan.HasComponent<WGArmWrestlingComponent>(human), Is.True);
            Assert.That(entMan.GetComponent<WGArmWrestlingComponent>(human).Phase, Is.EqualTo(entMan.GetComponent<WGArmWrestlingComponent>(oni).Phase),
                "not the same game for both");
        });

        // The Oni plays, the Human doesn't.
        var tired = 0f;
        for (var i = 0; i < pair.SecondsToTicks(10f); i++)
        {
            await server.WaitPost(() =>
            {
                if (!entMan.TryGetComponent<WGArmWrestlingComponent>(oni, out var comp))
                    return;

                var seconds = (float) (server.Timing.CurTime - comp.Start).TotalSeconds;
                game.SetPushing((oni, comp), comp.Grip + comp.Speed * 0.25f < WGArmWrestlingSystem.Band(seconds + 0.1f, comp.Phase));
                tired = MathF.Max(tired, entMan.GetComponent<StaminaComponent>(human).StaminaDamage);
            });
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGArmWrestlingComponent>(oni), Is.False, "it never ended");
                Assert.That(entMan.HasComponent<WGArmWrestlingComponent>(human), Is.False);
                Assert.That(tired, Is.InRange(20f, 31f), "it tired nobody, or too much");
                Assert.That(entMan.HasComponent<WGComfortComponent>(oni), Is.True, "the winner got nothing");
                Assert.That(entMan.HasComponent<WGComfortComponent>(human), Is.False);
            });
            Assert.That(system.TryChallenge(Host(), human), Is.False, "the loser was called out again at once");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LettingGoBeforeItStartsWinsNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGArmWrestleSystem>();

        EntityUid oni = default, human = default;
        Entity<WGArmWrestlerComponent> Host() => (oni, entMan.GetComponent<WGArmWrestlerComponent>(oni));
        async Task LetGo()
        {
            await server.WaitPost(() => server.System<WGArmWrestlingSystem>().LetGo((oni, entMan.GetComponent<WGArmWrestlingComponent>(oni))));
            await pair.RunTicksSync(2);
        }

        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            human = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
        });
        await CanineTestPlayers.Play(pair, oni, human);
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() => Assert.That(system.TryStart(Host(), human), Is.True));
        await LetGo();
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGArmWrestlingComponent>(human), Is.False);
            Assert.That(entMan.HasComponent<WGComfortComponent>(human), Is.False, "comfort for nothing");
            Assert.That(system.TryStart(Host(), human), Is.True, "it counted as a game");
        });

        // Once it is on, letting go loses it, and the wait is the same when the Oni is the one who lost.
        await pair.RunSeconds(3f);
        await LetGo();
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGComfortComponent>(human), Is.True);
            Assert.That(system.TryChallenge(Host(), human), Is.False);
            Assert.That(system.TryStart(Host(), human), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AShoveCallsItOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGArmWrestleSystem>();

        EntityUid oni = default, human = default, shover = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            human = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
            shover = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 2));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.TryStart((oni, entMan.GetComponent<WGArmWrestlerComponent>(oni)), human), Is.True);
            server.System<SharedCombatModeSystem>().SetInCombatMode(shover, true);
            server.System<SharedMeleeWeaponSystem>().AttemptDisarmAttack(shover, shover, entMan.GetComponent<MeleeWeaponComponent>(shover), human);
            Assert.That(entMan.HasComponent<WGArmWrestlingComponent>(human), Is.False);
            Assert.That(entMan.HasComponent<WGArmWrestlingComponent>(oni), Is.False, "the other one was left at it");
        });

        await pair.CleanReturnAsync();
    }
}
