#nullable enable
using Content.Server._WG.RaceOni.Breath;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.Breath;
using Content.Shared._WG.RMCCore.Tackle;
using Content.Shared.ActionBlocker;
using Content.Shared.Atmos.Components;
using Content.Shared.CombatMode;
using Content.Shared.Jittering;
using Content.Shared.Standing;
using Content.Shared.StatusEffect;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>A breath comes only of sitting still, is spent once, and does what it says on the feet, on the floor and in the hands.</summary>
[TestFixture]
[TestOf(typeof(WGOniBreathSystem))]
public sealed class BreathTest
{
    private static Entity<WGOniBreathComponent> Oni(IEntityManager entMan, EntityUid uid)
    {
        return (uid, entMan.GetComponent<WGOniBreathComponent>(uid));
    }

    [Test]
    public async Task SittingStillGathersThree()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        var system = server.System<WGSittingStillSystem>();
        var breath = server.System<WGOniBreathSystem>();
        var combat = server.System<SharedCombatModeSystem>();

        EntityUid oni = default, drunk = default, human = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            drunk = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 3));
            human = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, -3));
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(breath.Count(oni), Is.Zero, "started the shift with one");
            Assert.That(breath.TrySpend(oni), Is.False);
            Assert.That(breath.Count(human), Is.Zero);
            Assert.That(breath.TrySpend(human), Is.False);

            combat.SetInCombatMode(oni, true);
            server.System<WGAlcoholSystem>().HoldDrunkenness(drunk, 200f, false);
            Assert.That(system.TrySit(Oni(entMan, oni)), Is.True);
            Assert.That(system.TrySit(Oni(entMan, drunk)), Is.True);
            Assert.That(combat.IsInCombatMode(oni), Is.False, "sat down ready to fight");
            Assert.That(server.System<ActionBlockerSystem>().CanInteract(oni, null), Is.False, "acts while sitting");
        });
        await pair.RunSeconds(9f);
        await server.WaitAssertion(() =>
        {
            Assert.That(breath.Count(oni), Is.EqualTo(1));
            Assert.That(breath.Count(drunk), Is.Zero, "gathered breath drunk");
        });
        await pair.RunSeconds(26f);

        await server.WaitAssertion(() =>
        {
            Assert.That(breath.Count(oni), Is.EqualTo(3), "not three");
            Assert.That(breath.TrySpend(oni, 4), Is.False);
            Assert.That(breath.Count(oni), Is.EqualTo(3), "a refusal took some");
            Assert.That(breath.TrySpend(oni, 2), Is.True);
            Assert.That(breath.Count(oni), Is.EqualTo(1));

            entMan.GetComponent<WGOniBreathComponent>(oni).FadesAt = server.Timing.CurTime;
        });
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() => Assert.That(breath.Count(oni), Is.Zero, "it never fades"));

        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AShoveDisturbs(bool tackle)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);

        EntityUid oni = default, shover = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            shover = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
            if (!tackle)
                return;

            entMan.EnsureComponent<TackleComponent>(shover);
            entMan.EnsureComponent<TackleableComponent>(oni);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGSittingStillSystem>().TrySit(Oni(entMan, oni)), Is.True);
            server.System<SharedCombatModeSystem>().SetInCombatMode(shover, true);
            server.System<SharedMeleeWeaponSystem>().AttemptDisarmAttack(shover, shover, entMan.GetComponent<MeleeWeaponComponent>(shover), oni);
            Assert.That(entMan.HasComponent<WGSittingStillComponent>(oni), Is.False);
            Assert.That(server.System<WGOniBreathSystem>().Count(oni), Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ABreathSteadiesOneBlowOrGetsThemUp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        var system = server.System<WGLetBreathGoSystem>();
        var breath = server.System<WGOniBreathSystem>();
        var melee = server.System<WGMeleeCombatSystem>();
        var standing = server.System<StandingStateSystem>();

        EntityUid oni = default, human = default, knife = default;
        void Gather()
        {
            while (breath.TryGather(Oni(entMan, oni)))
            {
            }
        }

        WGMeleeCombatantComponent Fighter() => entMan.GetComponent<WGMeleeCombatantComponent>(oni);
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            human = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
            knife = entMan.SpawnAttachedTo("CombatKnife", OniTestFloor.At(map, 1));
            server.System<SharedCombatModeSystem>().SetInCombatMode(oni, true);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.TryRelease(Oni(entMan, oni)), Is.False, "let go of a breath they didn't have");
            Gather();
            OniTestFloor.Face(entMan, oni, true);
            void Hit() => melee.TryDefend(human, oni, knife, entMan.GetComponent<MeleeWeaponComponent>(knife), false);

            Assert.That(melee.TryStartWindup(oni, oni), Is.True);
            Hit();
            Assert.That(Fighter().WindupWeapon, Is.Null, "a hit no longer breaks an ordinary windup");
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.TryRelease(Oni(entMan, oni)), Is.True);
            Assert.That(breath.Count(oni), Is.EqualTo(2));
            Assert.That(melee.TryStartWindup(oni, oni), Is.True);
            melee.TryDefend(human, oni, knife, entMan.GetComponent<MeleeWeaponComponent>(knife), false);
            Assert.That(Fighter().WindupWeapon, Is.EqualTo(oni), "the breath didn't hold it");
            Assert.That(system.TryRelease(Oni(entMan, oni)), Is.False, "two at once");
            melee.EndWindup((oni, Fighter()));

            server.System<SharedStunSystem>().TryKnockdown(oni, TimeSpan.FromSeconds(20), true);
        });
        await pair.RunSeconds(6.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(standing.IsDown(oni), Is.True);
            Assert.That(system.TryRelease(Oni(entMan, oni)), Is.True);
            Assert.That(standing.IsDown(oni), Is.False, "still on the floor");
            Assert.That(breath.Count(oni), Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AClapBlowsOutFiresAndCompanyCalms()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);

        EntityUid oni = default, human = default, smoke = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            human = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
            smoke = entMan.SpawnAttachedTo("Smoke", OniTestFloor.At(map, -1));
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var flammable = server.System<FlammableSystem>();
            flammable.AdjustFireStacks(human, 3f, ignite: true);
            Assert.That(entMan.GetComponent<FlammableComponent>(human).OnFire, Is.True);
            var clap = server.System<WGLetBreathGoSystem>();
            Assert.That(clap.TryClap(Oni(entMan, oni)), Is.False);
            server.System<WGOniBreathSystem>().TryGather(Oni(entMan, oni));
            Assert.That(clap.TryClap(Oni(entMan, oni)), Is.True);
            Assert.That(entMan.GetComponent<FlammableComponent>(human).OnFire, Is.False);

            server.System<SharedJitteringSystem>().DoJitter(human, TimeSpan.FromMinutes(5), true);
            var breath = entMan.GetComponent<WGOniBreathComponent>(oni);
            Assert.That(breath.CompanyTime, Is.EqualTo(TimeSpan.FromMinutes(1)));
            breath.CompanyTime = TimeSpan.FromSeconds(3);
            Assert.That(server.System<WGSittingStillSystem>().TrySit(Oni(entMan, oni)), Is.True);
        });
        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(smoke), Is.True, "the smoke stayed");
            Assert.That(server.System<StatusEffectsSystem>().HasStatusEffect(human, "Jitter"), Is.False, "still shaking");

            // Getting up and sitting down again doesn't make it work a second time.
            var sitting = server.System<WGSittingStillSystem>();
            sitting.GetUp(oni);
            server.System<SharedJitteringSystem>().DoJitter(human, TimeSpan.FromMinutes(5), true);
            Assert.That(sitting.TrySit(Oni(entMan, oni)), Is.True);
        });
        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGSittingStillComponent>(oni), Is.True, "didn't stay down");
            Assert.That(server.System<StatusEffectsSystem>().HasStatusEffect(human, "Jitter"), Is.True, "calmed again at once");
        });

        await pair.CleanReturnAsync();
    }
}
