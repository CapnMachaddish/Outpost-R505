#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._EinsteinEngines.Power.Components;
using Content.Server._WG.Augments;
using Content.Server._WG.RaceIpc;
using Content.Server._WG.Synthetics;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._EinsteinEngines.Silicon.Components;
using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.ArmorSpecialization;
using Content.Shared._WG.Augments;
using Content.Shared._WG.RaceIpc;
using Content.Shared._WG.Synthetics;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Examine;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Gravity;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Power.Components;
using Content.Shared.Preferences;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceIpc;

/// <summary>A maker's kit changes how an IPC's limbs look and gives the pair one habit with a price, one maker at a time.</summary>
[TestFixture]
[TestOf(typeof(WGIpcMakerSystem))]
public sealed class MakerKitTest : WolfmedGameTest
{
    private const string Hephaestus = "WGIpcMakerHephaestus";
    private const string Xion = "WGIpcMakerXion";

    public override PoolSettings PoolSettings => PsDisconnected;

    private WGIpcMakerSystem Makers => SEntMan.System<WGIpcMakerSystem>();

    [Test]
    public async Task EveryKitFits()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var makers = SProtoMan.EnumeratePrototypes<WGIpcMakerPrototype>().ToList();
            Assert.That(makers, Has.Count.EqualTo(7));
            Assert.That(makers.Select(maker => maker.Habit), Is.Unique.And.None.EqualTo(WGIpcHabit.None));

            foreach (var maker in makers)
            {
                var ipc = SpawnIpc(map);
                Assert.That(ipc.Comp!.Active, Is.EqualTo(WGIpcHabit.None), "an IPC starts with a habit.");
                Assert.That(Makers.TryFit(ipc, maker.ID), Is.True, maker.ID);
                Assert.That(ipc.Comp!.Active, Is.EqualTo(maker.Habit), maker.ID);

                var worn = Chassis(ipc);
                Assert.That(maker.Limbs.Values.Select(limb => limb.Id), Is.SubsetOf(worn), $"{maker.ID} doesn't look like it.");
                Assert.That(worn, Has.Length.EqualTo(10), $"{maker.ID} added or lost a part.");
                Assert.That(Makers.TryFit(ipc, maker.ID), Is.False, "the same kit fits twice.");
                SEntMan.DeleteEntity(ipc);
            }
        });
    }

    [Test]
    public async Task PaintGivesNothingAndOneMakerAtATime()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            // What the creator does: the look alone.
            var painted = SpawnIpc(map);
            SEntMan.System<SharedHumanoidAppearanceSystem>().AddMarking(painted, "CyberLimbsMarkingXionLLeg", Color.White, forced: true);
            Makers.Refresh(painted);
            Assert.That(painted.Comp.Active, Is.EqualTo(WGIpcHabit.None), "paint gave a habit.");

            var ipc = SpawnIpc(map);
            Assert.That(Makers.TryFit(ipc, Hephaestus), Is.True);
            Assert.That(Makers.TryFit(ipc, Xion), Is.True);
            Assert.That(ipc.Comp!.Active, Is.EqualTo(WGIpcHabit.Grip));
            Assert.That(Chassis(ipc), Does.Contain("CyberLimbsMarkingHesphiastosLArm"), "the other pair lost its look.");

            // Half a pair is no pair.
            Assert.That(SEntMan.System<WGChassisPanelSystem>().TryDetach(ipc, Part(ipc, BodyPartType.Foot, BodyPartSymmetry.Left), ipc), Is.True);
            Assert.That(ipc.Comp!.Active, Is.EqualTo(WGIpcHabit.None), "the habit outlived the pair.");
            Assert.That(Makers.TryFit(ipc, "WGIpcMakerMorpheus"), Is.False, "a kit fits legs that aren't there.");
        });
    }

    /// <summary>What a character is saved with, its looks and its augments, is the same with a kit on.</summary>
    [Test]
    public async Task KitStaysOffTheSavedCharacter()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            // The default chassis is only filled in on the body, so the profile gets it written out, as a picked one is.
            var ipc = SpawnIpc(map);
            var picked = SEntMan.GetComponent<HumanoidAppearanceComponent>(ipc).MarkingSet.Markings[MarkingCategories.Chassis]
                .Select(marking => new Marking(marking))
                .ToList();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("IPC")
                .WithCharacterAppearance(HumanoidCharacterAppearance.DefaultWithSpecies("IPC").WithMarkings(picked));
            var saved = Saved();
            Assert.That(saved, Has.Length.EqualTo(10));

            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(ipc, profile);
            var augments = SEntMan.System<WGAugmentSystem>();
            var none = new Dictionary<WGAugmentPlace, WGAugmentChoice>();
            var parts = augments.ReadBody(ipc, none, none);
            var implants = augments.ReadImplants(ipc);

            foreach (var maker in SProtoMan.EnumeratePrototypes<WGIpcMakerPrototype>())
            {
                Assert.That(Makers.TryFit(ipc, maker.ID), Is.True, maker.ID);
                Assert.That(Saved(), Is.EqualTo(saved), $"{maker.ID} is in the saved looks.");
                Assert.That(augments.ReadBody(ipc, none, none), Is.EquivalentTo(parts), $"{maker.ID} would be saved as an augment.");
                Assert.That(augments.ReadImplants(ipc), Is.EquivalentTo(implants), $"{maker.ID} would be saved as an implant.");
            }

            return;

            string[] Saved() => profile.Appearance.Markings.Select(marking => marking.ToString()).ToArray();
        });
    }

    [Test]
    public async Task RefusesOthersAndHardware()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var kit = SEntMan.SpawnAttachedTo("WGIpcMakerKitXion", map.GridCoords);
            Assert.That(Makers.TryStartFitting((kit, SEntMan.GetComponent<WGIpcMakerKitComponent>(kit)), human), Is.False);

            var ipc = SpawnIpc(map);
            Assert.That(SProtoMan.Index<EntityPrototype>("WGAutosurgeonRightSmartlink").TryComp(out AutoSurgeonComponent? surgeon, SEntMan.ComponentFactory), Is.True);
            Assert.That(SEntMan.System<AutoSurgeonSystem>().WgApplyUpgrade(ipc, surgeon!), Is.True);
            Assert.That(Makers.TryFit(ipc, Hephaestus), Is.False, "a kit went on bought hardware.");
            Assert.That(Makers.TryFit(ipc, Xion), Is.True, "hardware in a hand keeps a kit off the legs.");
        });
    }

    [Test]
    public async Task HaulAndItsPrice()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var ipc = SpawnIpc(map);
            var crate = SEntMan.SpawnAttachedTo("CrateGenericSteel", map.GridCoords.Offset(new Vector2(0.5f, 0f)));
            var pulling = SEntMan.System<PullingSystem>();
            var speed = SEntMan.GetComponent<MovementSpeedModifierComponent>(ipc);
            var free = speed.SprintSpeedModifier;

            Assert.That(pulling.TryStartPull(ipc, crate), Is.True);
            Assert.That(speed.SprintSpeedModifier, Is.LessThan(free), "a crate slows nobody, so there is nothing to test.");
            Assert.That(Makers.TryFit(ipc, Hephaestus), Is.True);
            Assert.That(speed.SprintSpeedModifier, Is.EqualTo(free).Within(0.001f));

            var tools = new WGToolSpeedEvent();
            SEntMan.EventBus.RaiseLocalEvent(ipc, ref tools);
            Assert.That(tools.Multiplier, Is.EqualTo(0.8f).Within(0.001f));
        });
    }

    [Test]
    public async Task GripAndItsPrice()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<GravityComponent>(map.Grid);
            var ipc = SpawnIpc(map);
            var speed = SEntMan.GetComponent<MovementSpeedModifierComponent>(ipc);
            var free = speed.SprintSpeedModifier;
            Assert.That(Makers.TryFit(ipc, Xion), Is.True);
            Assert.That(Holds(ipc), Is.False, "the legs grip before they are told to.");

            Makers.SetGrip(ipc, true);
            Assert.That(Holds(ipc), Is.True);
            Assert.That(speed.SprintSpeedModifier, Is.LessThan(free * 0.7f));

            Assert.That(Makers.TryFit(ipc, "WGIpcMakerMorpheus"), Is.True);
            Assert.That(Holds(ipc), Is.False, "another maker's legs still grip.");
            Assert.That(speed.SprintSpeedModifier, Is.EqualTo(free).Within(0.001f));
        });
        return;

        bool Holds(EntityUid ipc)
        {
            var ev = new IsWeightlessEvent();
            SEntMan.EventBus.RaiseLocalEvent(ipc, ref ev);
            return ev is { Handled: true, IsWeightless: false };
        }
    }

    [Test]
    public async Task ThriftAndBraceComeOffAgain()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var ipc = SpawnIpc(map);
            var silicon = SEntMan.GetComponent<SiliconComponent>(ipc);
            var drinker = SEntMan.GetComponent<BatteryDrinkerComponent>(ipc);
            var pressure = SEntMan.EnsureComponent<MovedByPressureComponent>(ipc);
            var (draw, fill) = (silicon.DrainPerSecond, drinker.DrinkSpeed);

            Assert.That(Makers.TryFit(ipc, "WGIpcMakerMorpheus"), Is.True);
            Assert.That(silicon.DrainPerSecond, Is.EqualTo(draw * 0.8f).Within(0.001f));
            Assert.That(drinker.DrinkSpeed, Is.EqualTo(fill * 2f).Within(0.001f));

            var batteries = SEntMan.System<BatterySystem>();
            Assert.That(SEntMan.System<WGChassisPanelSystem>().TryGetCell(ipc, out var cell));
            Assert.That(batteries.WgFillAmount(cell!.Value, 100f), Is.EqualTo(50f).Within(0.01f));
            var spare = SEntMan.SpawnAttachedTo("PowerCellMedium", map.GridCoords);
            Assert.That(batteries.WgFillAmount(spare, 100f), Is.EqualTo(100f), "a cell outside the body fills slowly too.");

            Assert.That(Makers.TryFit(ipc, "WGIpcMakerShellguard"), Is.True);
            Assert.That(silicon.DrainPerSecond, Is.EqualTo(draw));
            Assert.That(drinker.DrinkSpeed, Is.EqualTo(fill));
            Assert.That(batteries.WgFillAmount(cell.Value, 100f), Is.EqualTo(100f));
            Assert.That(pressure.Enabled, Is.False);
            Assert.That(SEntMan.HasComponent<FootstepModifierComponent>(ipc), Is.True, "nobody hears it coming.");

            Assert.That(Makers.TryFit(ipc, Hephaestus), Is.True);
            Assert.That(pressure.Enabled, Is.True);
            Assert.That(SEntMan.HasComponent<FootstepModifierComponent>(ipc), Is.False);
        });
    }

    /// <summary>A recharging station fills the cell of an IPC with Morpheus legs at half its rate.</summary>
    [Test]
    public async Task ThriftSlowsAChargerToo()
    {
        var map = await CreateTestMap();
        Entity<WGIpcHabitComponent> plain = default, thrifty = default;
        var (plainBefore, thriftyBefore) = (0f, 0f);

        await Server.WaitAssertion(() =>
        {
            plain = SpawnIpc(map);
            thrifty = SpawnIpc(map);
            Assert.That(Makers.TryFit(thrifty, "WGIpcMakerMorpheus"), Is.True);
            foreach (var ipc in new[] { plain, thrifty })
            {
                Assert.That(SEntMan.System<WGChassisPanelSystem>().TryGetCell(ipc, out var cell));
                SEntMan.System<BatterySystem>().SetCharge(cell!.Value, cell.Value.Comp.MaxCharge * 0.1f, cell.Value.Comp);

                var charger = SEntMan.SpawnAttachedTo("BorgCharger", map.GridCoords);
                SEntMan.GetComponent<ChargerComponent>(charger).ChargeRate = 100f;
                var receiver = SEntMan.EnsureComponent<ApcPowerReceiverComponent>(charger);
                receiver.NeedsPower = false;
                receiver.Powered = true;
                var containers = SEntMan.System<SharedContainerSystem>();
                Assert.That(containers.TryGetContainer(charger, "entity_storage", out var inside), Is.True);
                Assert.That(containers.Insert(ipc.Owner, inside!), Is.True);
            }

            plainBefore = Charge(plain);
            thriftyBefore = Charge(thrifty);
        });
        await RunSeconds(2);

        await Server.WaitAssertion(() =>
        {
            var usual = Charge(plain) - plainBefore;
            Assert.That(usual, Is.GreaterThan(100f), "the station fills nobody, so there is nothing to test.");
            Assert.That(Charge(thrifty) - thriftyBefore, Is.EqualTo(usual / 2f).Within(usual * 0.1f));
        });
    }

    [Test]
    public async Task SnapPutsAHandBackFirmly()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var ipc = SpawnIpc(map);
            Assert.That(Makers.TryFit(ipc, "WGIpcMakerWardTakahashi"), Is.True);
            var hand = Part(ipc, BodyPartType.Hand, BodyPartSymmetry.Left);
            Assert.That(SEntMan.System<WGChassisPanelSystem>().TryDetach(ipc, hand, ipc), Is.True);
            Assert.That(ipc.Comp!.Active, Is.EqualTo(WGIpcHabit.None));

            var refit = new WGLimbRefitEvent(ipc);
            SEntMan.EventBus.RaiseLocalEvent(hand, ref refit);
            Assert.That(refit.DelayMultiplier, Is.EqualTo(2f));

            var limbs = SEntMan.System<WGSyntheticLimbSystem>();
            Assert.That(limbs.TryFindSocket(ipc, (hand, SEntMan.GetComponent<BodyPartComponent>(hand)), out var arm, out var slot), Is.True);
            Assert.That(limbs.TryReattach(ipc, hand, arm, slot, ipc), Is.True);
            Assert.That(SEntMan.HasComponent<WGLooseLimbComponent>(hand), Is.False, "the hand went back on loose.");
            Assert.That(ipc.Comp!.Active, Is.EqualTo(WGIpcHabit.Snap));
        });
    }

    [Test]
    public async Task SnapNeedsThePairAndNoOtherHabit()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var panel = SEntMan.System<WGChassisPanelSystem>();
            var ipc = SpawnIpc(map);
            Assert.That(Makers.TryFit(ipc, "WGIpcMakerWardTakahashi"), Is.True);
            var left = Part(ipc, BodyPartType.Arm, BodyPartSymmetry.Left);
            var right = Part(ipc, BodyPartType.Arm, BodyPartSymmetry.Right);
            var leftHand = Part(ipc, BodyPartType.Hand, BodyPartSymmetry.Left);
            Assert.That(panel.TryDetach(ipc, left, ipc), Is.True);
            Assert.That(SEntMan.GetComponent<BodyPartComponent>(leftHand).Body, Is.Null, "the hand stayed on the body without its arm.");
            Assert.That(Snaps(ipc, left), Is.True, "an arm waits for the hand that has to follow it.");

            // The arm goes on first, then its hand, both firmly.
            var limbs = SEntMan.System<WGSyntheticLimbSystem>();
            foreach (var limb in new[] { left, leftHand })
            {
                Assert.That(limbs.TryFindSocket(ipc, (limb, SEntMan.GetComponent<BodyPartComponent>(limb)), out var parent, out var slot), Is.True);
                Assert.That(limbs.TryReattach(ipc, limb, parent, slot, ipc), Is.True);
                Assert.That(SEntMan.HasComponent<WGLooseLimbComponent>(limb), Is.False, "it went back on loose.");
            }

            Assert.That(ipc.Comp!.Active, Is.EqualTo(WGIpcHabit.Snap));

            Assert.That(panel.TryDetach(ipc, left, ipc), Is.True);
            Assert.That(panel.TryDetach(ipc, right, ipc), Is.True);
            Assert.That(Snaps(ipc, left), Is.False, "one arm is enough.");

            var other = SpawnIpc(map);
            Assert.That(Makers.TryFit(other, "WGIpcMakerWardTakahashi"), Is.True);
            var hand = Part(other, BodyPartType.Hand, BodyPartSymmetry.Left);

            // Fitting a kit takes the last one's mark off, so the arms get theirs back, as if they came from another IPC.
            Assert.That(Makers.TryFit(other, Xion), Is.True);
            foreach (var part in new[] { hand, Part(other, BodyPartType.Hand, BodyPartSymmetry.Right), Part(other, BodyPartType.Arm, BodyPartSymmetry.Left), Part(other, BodyPartType.Arm, BodyPartSymmetry.Right) })
            {
                SEntMan.EnsureComponent<WGIpcMakerPartComponent>(part).Maker = "WGIpcMakerWardTakahashi";
            }

            Makers.Refresh(other);
            Assert.That(other.Comp.Active, Is.EqualTo(WGIpcHabit.Grip));
            Assert.That(panel.TryDetach(other, hand, other), Is.True);
            Assert.That(Snaps(other, hand), Is.False, "two habits at a time.");
        });
        return;

        bool Snaps(EntityUid ipc, EntityUid limb)
        {
            var refit = new WGLimbRefitEvent(ipc);
            SEntMan.EventBus.RaiseLocalEvent(limb, ref refit);
            Assert.That(refit.DelayMultiplier, Is.EqualTo(refit.Loose ? 1f : 2f), "the price and the habit come apart.");
            return !refit.Loose;
        }
    }

    [Test]
    public async Task TouchFindsAWoundAndCostsAGrip()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var ipc = SpawnIpc(map);
            var hand = SEntMan.GetComponent<WolfmedBodyPartComponent>(Part(ipc, BodyPartType.Hand, BodyPartSymmetry.Left));
            var usual = hand.AmputationThresholds.ToDictionary(pair => pair.Key, pair => pair.Value.Float());
            Assert.That(usual, Is.Not.Empty);
            Assert.That(Makers.TryFit(ipc, "WGIpcMakerZengHu"), Is.True);
            foreach (var (type, threshold) in hand.AmputationThresholds)
            {
                Assert.That(threshold.Float(), Is.EqualTo(usual[type] * 0.75f).Within(0.05f));
            }

            var patient = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var touch = SEntMan.System<WGIpcTouchSystem>();
            Assert.That(touch.Feel(ipc, patient).ToString(), Does.Contain("no wounds").And.Contain("strong"));

            // Only the patient knows about an ache.
            Assert.That(SEntMan.System<WoundSystem>().CreateOrMergeWound(Part(patient, BodyPartType.Arm, BodyPartSymmetry.Left), "BoneFractureWound", 12), Is.Not.Null);
            var own = SEntMan.System<WolfmedVisualInspectionSystem>().GetLook(patient, patient, true)!.Parts;
            Assert.That(own, Is.Not.Empty, "the patient feels nothing, so there is nothing to give away.");
            Assert.That(touch.Feel(ipc, patient).ToString(), Does.Contain("no wounds"), "a stranger's hands know what only the patient feels.");

            var cut = new DamageSpecifier(SProtoMan.Index<DamageTypePrototype>("Slash"), FixedPoint2.New(25));
            Assert.That(SEntMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(patient, Part(patient, BodyPartType.Torso, BodyPartSymmetry.None), cut, ignoreResistances: true));
            var suit = SEntMan.SpawnAttachedTo("ClothingUniformJumpsuitColorGrey", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(patient, suit, "jumpsuit", true, true), Is.True);
            Assert.That(touch.Feel(ipc, patient).ToString(), Does.Not.Contain("no wounds"), "clothes hide a wound from the hands.");

            // A hand that comes off ends the habit, and has its usual limits again.
            Assert.That(SEntMan.System<WGChassisPanelSystem>().TryDetach(ipc, Part(ipc, BodyPartType.Hand, BodyPartSymmetry.Left), ipc), Is.True);
            Assert.That(ipc.Comp!.Active, Is.EqualTo(WGIpcHabit.None));
            foreach (var (type, threshold) in hand.AmputationThresholds)
            {
                Assert.That(threshold.Float(), Is.EqualTo(usual[type]).Within(0.05f), "the loose hand stayed weak.");
            }
        });
    }

    [Test]
    public async Task LampDrainsTheCell()
    {
        var map = await CreateTestMap();
        Entity<WGIpcHabitComponent> ipc = default;
        var before = 0f;

        await Server.WaitAssertion(() =>
        {
            ipc = SpawnIpc(map);
            Assert.That(Makers.TryFit(ipc, "WGIpcMakerBishop"), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(ipc, new WGIpcLampActionEvent { Performer = ipc });
            Assert.That(ipc.Comp!.Lamp, Is.Not.Null);
            before = Charge(ipc);
        });
        await RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Charge(ipc), Is.LessThan(before - 0.5f), "the lights are free.");
            SEntMan.EventBus.RaiseLocalEvent(ipc, new WGIpcLampActionEvent { Performer = ipc });
            Assert.That(ipc.Comp!.Lamp, Is.Null);
        });
    }

    private float Charge(EntityUid ipc)
    {
        Assert.That(SEntMan.System<WGChassisPanelSystem>().TryGetCell(ipc, out var cell));
        return cell!.Value.Comp.CurrentCharge;
    }

    private Entity<WGIpcHabitComponent> SpawnIpc(TestMapData map)
    {
        var ipc = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
        var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(ipc);

        // A mob spawned without a profile has no chassis markings; a character always has all ten.
        if (Chassis(ipc).Length == 0)
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(ipc, HumanoidCharacterProfile.DefaultWithSpecies("IPC"), humanoid);
        return (ipc, SEntMan.GetComponent<WGIpcHabitComponent>(ipc));
    }

    private string[] Chassis(EntityUid ipc)
    {
        return SEntMan.GetComponent<HumanoidAppearanceComponent>(ipc).MarkingSet.Markings.TryGetValue(MarkingCategories.Chassis, out var worn)
            ? worn.Select(marking => marking.MarkingId).ToArray()
            : Array.Empty<string>();
    }

    private EntityUid Part(EntityUid body, BodyPartType type, BodyPartSymmetry side)
    {
        return SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, type, symmetry: side).First().Id;
    }
}
