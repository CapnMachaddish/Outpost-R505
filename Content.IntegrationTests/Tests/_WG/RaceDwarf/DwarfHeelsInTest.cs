#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceDwarf;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.RaceDwarf;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Repairable;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Melee.Components;
using Robust.Shared.GameObjects;
using static Content.IntegrationTests.Tests._WG.RaceDwarf.DwarfTestFloor;

namespace Content.IntegrationTests.Tests._WG.RaceDwarf;

/// <summary>One job is seen through hits and shoves. A stun ends it, giving up costs a wait, and a door is no such job.</summary>
[TestFixture]
[TestOf(typeof(WGHeelsInSystem))]
public sealed class DwarfHeelsInTest : WolfmedGameTest
{
    private EntityUid _dwarf;
    private EntityUid _wall;
    private EntityUid _tool;

    private WGHeelsInSystem Heels => SEntMan.System<WGHeelsInSystem>();
    private SharedDoAfterSystem DoAfters => SEntMan.System<SharedDoAfterSystem>();
    private bool Rooted => SEntMan.HasComponent<WGHeelsDugInComponent>(_dwarf);

    [Test]
    public async Task HitsAndShovesDontBreakTheJob()
    {
        var map = await SetUpJob();
        await Server.WaitAssertion(() =>
        {
            var crate = SEntMan.SpawnAtPosition("CrateGenericSteel", At(map, 0, 1));
            Assert.That(SEntMan.System<PullingSystem>().TryStartPull(_dwarf, crate), Is.True);
            Heels.Toggle(Ent());
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Rooted, Is.False, "it was rooted before there was a job.");
            Assert.That(StartRepair(_wall), Is.True);
        });
        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Rooted, Is.True);
            Assert.That(Ent().Comp.NextUse, Is.GreaterThan(SGameTiming.CurTime + TimeSpan.FromSeconds(110)));
            Hurt();
            var winded = SEntMan.GetComponent<StaminaComponent>(_dwarf).StaminaDamage;
            var shove = new DisarmedEvent(_dwarf, _wall, 0.1f);
            SEntMan.EventBus.RaiseLocalEvent(_dwarf, ref shove);
            Assert.That(SEntMan.GetComponent<StaminaComponent>(_dwarf).StaminaDamage, Is.GreaterThan(winded), "the shove cost nothing.");
            Assert.That(SEntMan.GetComponent<PullerComponent>(_dwarf).Pulling, Is.Null, "the shove didn't break the pull.");
            Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(_dwarf, _tool), Is.True, "the shove took the tool away.");
            Assert.That(Running(), Is.EqualTo(1), "the hit broke the job.");
        });
        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Running(), Is.Zero);
            Assert.That(Rooted, Is.False, "it stayed rooted after the job.");
            Heels.Toggle(Ent());
            Assert.That(SEntMan.HasComponent<WGHeelsInActiveComponent>(_dwarf), Is.False, "there was no wait.");

            // Without its heels in, a hit breaks the job as it always did.
            Assert.That(StartRepair(_wall), Is.True);
            Hurt();
            Assert.That(Running(), Is.Zero);
        });
    }

    [Test]
    public async Task ThrowsEndItAndABlowsPushDoesnt()
    {
        await SetUpJob();
        await DigIn();
        await Server.WaitAssertion(() =>
        {
            // As a bat does, and then as a blast does.
            var blow = new MeleeThrowOnHitStartEvent(_tool, _wall);
            SEntMan.EventBus.RaiseLocalEvent(_dwarf, ref blow);
            SEntMan.System<ThrowingSystem>().TryThrow(_dwarf, new Vector2(-1f, 0f), 5f);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Running(), Is.EqualTo(1), "a blow that throws people back broke the job.");
            SEntMan.System<ThrowingSystem>().TryThrow(_dwarf, new Vector2(-1f, 0f), 5f);
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Running(), Is.Zero, "a blast left the dwarf at work.");
            Assert.That(Rooted, Is.False);
        });
    }

    [Test]
    public async Task AWelderRepairIsAJob()
    {
        var map = await SetUpJob("Welder");
        EntityUid window = default;
        await Server.WaitAssertion(() =>
        {
            SEntMan.DeleteEntity(_wall);
            // Most structures take only a nanite applicator. A window takes a welder.
            window = SEntMan.SpawnAtPosition("Window", At(map, 1));
            var blunt = new DamageSpecifier(SProtoMan.Index<DamageTypePrototype>("Blunt"), 5);
            SEntMan.System<DamageableSystem>().TryChangeDamage(window, blunt, true);
            Assert.That(SEntMan.GetComponent<DamageableComponent>(window).TotalDamage.Float(), Is.GreaterThan(0f), "Precondition: it is whole.");
            Heels.Toggle(Ent());
            UseOn(window);
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Rooted, Is.True, "a welder repair is no job.");
            Hurt();
        });
        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DamageableComponent>(window).TotalDamage.Float(), Is.Zero, "the hit broke the repair.");
            Assert.That(Rooted, Is.False);
        });
    }

    [Test]
    public async Task OnlyBuildingUpIsAJob()
    {
        var map = await SetUpJob("Welder");
        EntityUid door = default, girder = default;
        await Server.WaitAssertion(() =>
        {
            Heels.Toggle(Ent());
            // The welder takes a wall apart.
            UseOn(_wall);
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Running(), Is.EqualTo(1), "Precondition: the welder does nothing to the wall.");
            Assert.That(Rooted, Is.False, "taking a wall apart is a job.");
            StopAll();
            SEntMan.DeleteEntity(_wall);
            door = SEntMan.SpawnAtPosition("Airlock", At(map, 1));
            UseOn(door);
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Running(), Is.EqualTo(1), "Precondition: the welder does nothing to the airlock.");
            Assert.That(Rooted, Is.False, "welding a door is a job.");
            StopAll();
            SEntMan.DeleteEntity(door);

            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryDrop(_dwarf, _tool), Is.True);
            _tool = SEntMan.SpawnAtPosition("SheetSteel10", At(map, 0));
            Assert.That(hands.TryPickup(_dwarf, _tool), Is.True);
            girder = SEntMan.SpawnAtPosition("Girder", At(map, 1));
            UseOn(girder);
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(Rooted, Is.True, "building a wall is no job."));
    }

    [Test]
    public async Task AStunEndsIt()
    {
        await SetUpJob();
        await DigIn();
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<SharedStunSystem>().TryParalyze(_dwarf, TimeSpan.FromSeconds(2), true), Is.True));
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Running(), Is.Zero, "a stunned dwarf kept working.");
            Assert.That(Rooted, Is.False);
            Assert.That(Ent().Comp.NextUse, Is.GreaterThan(SGameTiming.CurTime), "being stopped gave the use back.");
        });
    }

    [Test]
    public async Task GivingUpCosts()
    {
        await SetUpJob();
        await DigIn();
        await Server.WaitAssertion(() =>
        {
            Heels.Toggle(Ent());
            Assert.That(Running(), Is.Zero, "giving up didn't stop the job.");
            Assert.That(Rooted, Is.False);
            Assert.That((Ent().Comp.NoJobsUntil - SGameTiming.CurTime).TotalSeconds, Is.EqualTo(20).Within(0.1));
            Assert.That(StartRepair(_wall), Is.True);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Running(), Is.Zero, "it went straight on to another job.");
            Ent().Comp.NoJobsUntil = SGameTiming.CurTime;
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(StartRepair(_wall), Is.True));
        await RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(Running(), Is.EqualTo(1)));
    }
    [Test]
    public async Task DoorsPeopleAndGunsAreNoJob()
    {
        var map = await SetUpJob();
        await Server.WaitAssertion(() =>
        {
            var jobs = SEntMan.System<WGHeelsInJobsSystem>();
            Assert.That(jobs.IsJob(Repair(_wall)), Is.True);
            Assert.That(jobs.IsJob(Repair(SEntMan.SpawnAtPosition("Airlock", At(map, -2)))), Is.False);
            Assert.That(jobs.IsJob(Repair(SEntMan.SpawnAtPosition("MobHuman", At(map, 0, 1)))), Is.False);
            Assert.That(jobs.IsJob(Repair(SEntMan.SpawnAtPosition("WeaponPistolMk58", At(map, 0, -1)))), Is.False);
            var other = new DoAfterArgs(SEntMan, _dwarf, 5f, new CableCuttingFinishedEvent(), _dwarf, _wall);
            Assert.That(jobs.IsJob(other), Is.False, "a kind of job nobody listed counted.");
        });
    }

    private async Task DigIn()
    {
        await Server.WaitAssertion(() =>
        {
            Heels.Toggle(Ent());
            Assert.That(StartRepair(_wall), Is.True);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(Rooted, Is.True));
    }

    private async Task<TestMapData> SetUpJob(string tool = "Wrench")
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            Lay(SEntMan, map, -3, 3);
            _dwarf = SEntMan.SpawnAtPosition("MobDwarf", At(map, 0));
            _wall = SEntMan.SpawnAtPosition("WallSolid", At(map, 1));
            _tool = SEntMan.SpawnAtPosition(tool, At(map, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(_dwarf, _tool), Is.True);
            if (tool == "Welder")
                Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(_tool), Is.True);
        });
        await RunTicksSync(2);
        return map;
    }

    private DoAfterArgs Repair(EntityUid target)
    {
        return new DoAfterArgs(SEntMan, _dwarf, 5f, new RepairFinishedEvent(), target, target, _tool)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true,
        };
    }

    /// <summary>Uses what is in the dwarf's hand on something, as a click does.</summary>
    private void UseOn(EntityUid target)
    {
        var at = SEntMan.GetComponent<TransformComponent>(target).Coordinates;
        SEntMan.EventBus.RaiseLocalEvent(target, new InteractUsingEvent(_dwarf, _tool, target, at), true);
    }

    private void StopAll()
    {
        foreach (var job in SEntMan.GetComponent<DoAfterComponent>(_dwarf).DoAfters.Values.ToArray())
        {
            DoAfters.Cancel(job.Id);
        }
    }

    private bool StartRepair(EntityUid target)
    {
        return DoAfters.TryStartDoAfter(Repair(target));
    }

    private int Running()
    {
        return SEntMan.GetComponent<DoAfterComponent>(_dwarf).DoAfters.Values.Count(job => !job.Cancelled && !job.Completed);
    }

    private void Hurt()
    {
        var blunt = new DamageSpecifier(SProtoMan.Index<DamageTypePrototype>("Blunt"), 15);
        SEntMan.System<DamageableSystem>().TryChangeDamage(_dwarf, blunt, true, targetPart: TargetBodyPart.LeftArm);
    }

    private Entity<WGHeelsInComponent> Ent()
    {
        return (_dwarf, SEntMan.GetComponent<WGHeelsInComponent>(_dwarf));
    }
}
