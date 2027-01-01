using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.CharacterStudio;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.BodyRig;
using Content.Server._WG.Synthetics;
using Content.Server._WG.Wolfmed.Wounds;
using Content.Server.Mech.Systems;
using Content.Server.Station.Systems;
using Content.Shared._Goobstation.DoAfter;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Starlight.Movement.Components;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Synthetics;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Ensnaring;
using Content.Shared.Ensnaring.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mech.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Preferences;
using Content.Shared.Rejuvenate;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>The oddest bodies the rules let through, in what is written for a body of two arms and two legs.</summary>
[TestOf(typeof(ServerBodyRigSystem))]
public sealed class BodyRigExtremeBodiesTest : InteractionTest
{
    /// <summary>A body the rules let through.</summary>
    public enum Extreme
    {
        /// <summary>Neither hands nor legs, nor anything else that does something.</summary>
        Stump,

        /// <summary>No arms, and four hands on the torso.</summary>
        TorsoHands,

        /// <summary>A single tail that holds and carries.</summary>
        Tail,

        /// <summary>Two left arms on a segment, and no right one.</summary>
        LeftArms,
    }

    protected override string PlayerPrototype => "MobHuman";

    private BodyRigData _human = default!;
    private SharedBodySystem _bodies = default!;

    private BodyRigLimbsComponent Limbs => SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer);

    private BodyComponent Body => SEntMan.GetComponent<BodyComponent>(SPlayer);

    private EntityUid Torso => Body.RootContainer.ContainedEntity!.Value;

    public override async Task Setup()
    {
        await base.Setup();
        _bodies = SEntMan.System<SharedBodySystem>();
        await Client.WaitPost(() => _human = CEntMan.System<ClientBodyRigSystem>().Template("Human", Sex.Male)!);
    }

    private static int Add(BodyRigData rig, BodyRigKind kind, int parent, BodyRigSide side = BodyRigSide.Middle)
    {
        rig.Parts.Add(new BodyRigPart
        {
            Name = $"{kind} {rig.Parts.Count}",
            Kind = kind,
            Side = side,
            Parent = parent,
            Pixels = (byte[]) rig.Parts[0].Pixels.Clone(),
        });

        return rig.Parts.Count - 1;
    }

    private static int TorsoOf(BodyRigData rig)
    {
        return rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Torso);
    }

    private BodyRigData Make(Extreme extreme)
    {
        var rig = _human.Clone();
        foreach (var kind in new[] { BodyRigKind.Hand, BodyRigKind.Foot, BodyRigKind.Arm, BodyRigKind.Leg })
        {
            if (kind is BodyRigKind.Foot or BodyRigKind.Leg && extreme is Extreme.TorsoHands or Extreme.LeftArms)
                continue;

            for (var i = rig.Parts.Count - 1; i >= 0; i--)
            {
                if (rig.Parts[i].Kind == kind)
                    StudioBody.Remove(rig, i);
            }
        }

        switch (extreme)
        {
            case Extreme.TorsoHands:
                for (var i = 0; i < 4; i++)
                {
                    Add(rig, BodyRigKind.Hand, TorsoOf(rig), i < 2 ? BodyRigSide.Left : BodyRigSide.Right);
                }

                break;
            case Extreme.Tail:
                rig.Parts[Add(rig, BodyRigKind.Tail, TorsoOf(rig))].Abilities = BodyRigAbility.Holds | BodyRigAbility.Moves;
                break;
            case Extreme.LeftArms:
                var segment = Add(rig, BodyRigKind.Segment, TorsoOf(rig));
                for (var i = 0; i < 2; i++)
                {
                    Add(rig, BodyRigKind.Hand, Add(rig, BodyRigKind.Arm, segment, BodyRigSide.Left), BodyRigSide.Left);
                }

                break;
        }

        Assert.That(BodyRigRules.Validate(rig.Clone(), BodyRigRules.Limits.Default), Is.Null);
        return rig;
    }

    private void Fit(BodyRigData rig, EntityUid? on = null)
    {
        var uid = on ?? SPlayer;
        var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(uid);
        humanoid.BodyRig = ServerBodyRigSystem.Hash(rig);
        SEntMan.Dirty(uid, humanoid);
        SEntMan.System<ServerBodyRigSystem>().FitLimbs(uid, humanoid.BodyRig, rig);
    }

    private List<string> Shape(EntityUid body)
    {
        return _bodies.GetBodyChildren(body)
            .Select(part => $"{part.Component.PartType} {part.Component.Symmetry}")
            .Order()
            .ToList();
    }

    /// <summary>It is what it was made, stays so when it is fitted again or rejuvenated, and goes back to its species' shape.</summary>
    [Test]
    public async Task StaysAndGoesBack([Values] Extreme extreme)
    {
        await Server.WaitAssertion(() =>
        {
            var move = SEntMan.GetComponent<MovementSpeedModifierComponent>(SPlayer);
            var sprint = move.BaseSprintSpeed;
            // The test's player is short of a hand.
            var human = SEntMan.SpawnAttachedTo(PlayerPrototype, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            var before = Shape(human);
            SEntMan.DeleteEntity(human);
            var rig = Make(extreme);
            Fit(rig);
            var parts = _bodies.GetBodyChildren(SPlayer).Select(part => part.Id).ToList();
            void IsWhole(string when)
            {
                Assert.Multiple(() =>
                {
                    Assert.That(Hands.Count, Is.EqualTo(BodyRigRules.Count(rig, BodyRigAbility.Holds)), when);
                    Assert.That(Body.LegEntities, Has.Count.EqualTo(BodyRigRules.Count(rig, BodyRigAbility.Moves)), when);
                    Assert.That(_bodies.GetBodyChildren(SPlayer).Select(part => part.Id), Is.EquivalentTo(parts), when);
                });
            }

            IsWhole("Fitted");
            Fit(rig);
            IsWhole("Fitted again");
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, new RejuvenateEvent());
            IsWhole("Rejuvenated");

            // Another appearance, as a DNA scrambler gives.
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer, HumanoidCharacterProfile.DefaultWithSpecies("Human"));
            Assert.Multiple(() =>
            {
                Assert.That(Shape(SPlayer), Is.EqualTo(before));
                Assert.That(Hands.Count, Is.EqualTo(2));
                Assert.That(Body.LegEntities, Has.Count.EqualTo(2));
                Assert.That(Body.RequiredLegs, Is.EqualTo(2));
                Assert.That(move.BaseSprintSpeed, Is.EqualTo(sprint).Within(0.01f));
                Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer).BodyRig, Is.Null);
            });
        });
    }

    /// <summary>On low power one of what holds things works, whatever it is, and the rest works again afterwards.</summary>
    [Test]
    public async Task LowPowerLeavesOne([Values] Extreme extreme)
    {
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBiotype(WGBiotype.Synthetic);
            var mob = SEntMan.System<StationSpawningSystem>()
                .SpawnPlayerMob(SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates, job: null, profile, station: null);
            Fit(Make(extreme), mob);
            var hands = SEntMan.GetComponent<HandsComponent>(mob);
            var all = hands.Hands.Keys.ToList();
            var system = SEntMan.System<WGLowPowerSystem>();
            Assert.That(system.SetLowPower(mob, true), Is.True);
            Assert.That(hands.Count, Is.EqualTo(Math.Min(1, all.Count)));

            // Each can be had in turn.
            var low = SEntMan.GetComponent<WGLowPowerComponent>(mob);
            var had = hands.Hands.Keys.ToHashSet();
            foreach (var part in _bodies.GetBodyChildren(mob).Select(part => part.Id).ToList())
            {
                low.NextSwitch = default;
                if (system.TrySwitchArm(mob, part))
                    had.UnionWith(hands.Hands.Keys);
            }

            Assert.That(had, Is.EquivalentTo(all));
            system.SetLowPower(mob, false);
            Assert.That(hands.Hands.Keys, Is.EquivalentTo(all));
            SEntMan.DeleteEntity(mob);
        });
    }

    /// <summary>All but the torso and the head can be cut off, is listed by what looks for limbs to treat or take, and crumbles.</summary>
    [Test]
    public async Task LimbsAreFound([Values] Extreme extreme)
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Make(extreme);
            Fit(rig);
            var limbs = rig.Parts.Count(part => part.Kind is not (BodyRigKind.None or BodyRigKind.Torso or BodyRigKind.Head));
            var severable = _bodies.WgSeverable(SPlayer);
            Assert.That(severable, Has.Count.EqualTo(limbs));
            var hits = SEntMan.System<WolfmedPartHitSystem>();
            foreach (var (part, comp) in severable)
            {
                Assert.That(hits.CrumbleSeconds(part), Is.GreaterThan(0f), $"A charred {comp.PartType} never crumbles.");
            }

            Assert.That(hits.CrumbleSeconds(Torso), Is.Null);
            Assert.That(_bodies.WgIsHandless(SPlayer), Is.EqualTo(Hands.Count == 0));
        });
    }

    /// <summary>A segment that the head is on doesn't come off, so it doesn't crumble either.</summary>
    [Test]
    public async Task CoreDoesNotCrumble()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Make(Extreme.Stump);
            var neck = Add(rig, BodyRigKind.Segment, TorsoOf(rig));
            rig.Parts.First(part => part.Kind == BodyRigKind.Head).Parent = neck;
            Assert.That(BodyRigRules.Validate(rig.Clone(), BodyRigRules.Limits.Default), Is.Null);
            Fit(rig);
            Assert.That(SEntMan.System<WolfmedPartHitSystem>().CrumbleSeconds(Limbs.Shows[neck]), Is.Null);
            Assert.That(_bodies.WgSeverable(SPlayer), Is.Empty);
        });
    }

    /// <summary>Whoever was made without hands still gets out of a snare; hands are needed by those who have some.</summary>
    [Test]
    public async Task HandlessWriggleOut([Values(Extreme.Stump, Extreme.TorsoHands)] Extreme extreme)
    {
        await Server.WaitAssertion(() =>
        {
            Fit(Make(extreme));
            var bola = SEntMan.SpawnAttachedTo("Bola", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            var comp = SEntMan.GetComponent<EnsnaringComponent>(bola);
            var system = SEntMan.System<SharedEnsnareableSystem>();
            Assert.That(system.TryEnsnare(SPlayer, bola, comp), Is.True);
            system.TryFree(SPlayer, SPlayer, bola, comp);
            var doing = SEntMan.GetComponent<DoAfterComponent>(SPlayer).DoAfters.Values.Where(d => d.Args.Used == bola).ToList();
            Assert.That(doing, Has.Count.EqualTo(1));
            Assert.That(doing[0].Args.NeedHand, Is.EqualTo(extreme == Extreme.TorsoHands));
            SEntMan.System<SharedDoAfterSystem>().Cancel(doing[0].Id);
            system.ForceFree(bola, comp);
            SEntMan.DeleteEntity(bola);
        });
    }

    /// <summary>Only one made without hands is helped out of things. One that lost them all is not.</summary>
    [Test]
    public async Task AmputeesAreNotHandless()
    {
        await Server.WaitAssertion(() =>
        {
            Fit(Make(Extreme.TorsoHands));
            foreach (var (hand, _) in _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Hand).ToList())
            {
                var (on, slot) = _bodies.GetParentPartAndSlotOrNull(hand)!.Value;
                Assert.That(_bodies.DetachPart(on, slot, hand), Is.True);
            }

            Assert.That(Hands.Count, Is.Zero);
            Assert.That(_bodies.WgIsHandless(SPlayer), Is.False);
            Fit(Make(Extreme.Stump));
            Assert.That(_bodies.WgIsHandless(SPlayer), Is.True);
        });

        await RunTicks(5);
        await Client.WaitAssertion(() => Assert.That(CEntMan.System<SharedBodySystem>().WgIsHandless(CPlayer), Is.True));
    }

    /// <summary>What is held stays in hand when the hands are made anew, as far as there are hands for it.</summary>
    [Test]
    [TestCase(Extreme.Stump, 0)]
    [TestCase(Extreme.TorsoHands, 2)]
    [TestCase(Extreme.Tail, 1)]
    [TestCase(Extreme.LeftArms, 2)]
    public async Task HeldItemsStayHeld(Extreme extreme, int kept)
    {
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            var at = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var human = SEntMan.SpawnAttachedTo(PlayerPrototype, at);
            var items = new[] { "Wrench", "Crowbar" }.Select(item => SEntMan.SpawnAttachedTo(item, at)).ToList();
            foreach (var item in items)
            {
                Assert.That(hands.TryPickupAnyHand(human, item, checkActionBlocker: false, animate: false), Is.True);
            }

            Fit(Make(extreme), human);
            Assert.That(hands.EnumerateHeld(human).Count(items.Contains), Is.EqualTo(kept));
            foreach (var item in items)
            {
                SEntMan.DeleteEntity(item);
            }

            SEntMan.DeleteEntity(human);
        });
    }

    /// <summary>The one foot left of two on a side is its species' foot again, and the body goes at full speed.</summary>
    [Test]
    public async Task LimbsGoBackToTheirOwnSlots()
    {
        await Server.WaitAssertion(() =>
        {
            var human = SEntMan.SpawnAttachedTo(PlayerPrototype, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            var movement = SEntMan.System<MovementSpeedModifierSystem>();
            var move = SEntMan.GetComponent<MovementSpeedModifierComponent>(human);
            movement.RefreshMovementSpeedModifiers(human);
            var sprint = move.CurrentSprintSpeed;
            var rig = _human.Clone();
            var leg = rig.Parts.FindIndex(part => part is { Kind: BodyRigKind.Leg, Side: BodyRigSide.Left });
            Add(rig, BodyRigKind.Foot, leg, BodyRigSide.Left);
            Fit(rig, human);

            var feet = _bodies.GetBodyChildrenOfType(human, BodyPartType.Foot, symmetry: BodyPartSymmetry.Left).ToList();
            Assert.That(feet, Has.Count.EqualTo(2));
            var lost = feet.Single(foot => _bodies.GetParentPartAndSlotOrNull(foot.Id)!.Value.Slot == "left foot").Id;
            var (on, slot) = _bodies.GetParentPartAndSlotOrNull(lost)!.Value;
            Assert.That(_bodies.DetachPart(on, slot, lost), Is.True);

            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(human, HumanoidCharacterProfile.DefaultWithSpecies("Human"));
            movement.RefreshMovementSpeedModifiers(human);
            var foot = _bodies.GetBodyChildrenOfType(human, BodyPartType.Foot, symmetry: BodyPartSymmetry.Left).Single().Id;
            Assert.Multiple(() =>
            {
                Assert.That(_bodies.GetParentPartAndSlotOrNull(foot), Is.EqualTo((on, "left foot")));
                Assert.That(SEntMan.GetComponent<BodyPartComponent>(on).Children.Keys, Has.None.EqualTo("left foot 1"));
                Assert.That(SEntMan.GetComponent<BodyComponent>(human).RequiredLegs, Is.EqualTo(2));
                Assert.That(move.CurrentSprintSpeed, Is.EqualTo(sprint).Within(0.01f));
            });
            SEntMan.DeleteEntity(human);
        });
    }

    /// <summary>A body that draws no head shows the wounds of the one it has on its torso.</summary>
    [Test]
    public async Task HeadWoundsShowOnTheTorso()
    {
        var rig = Make(Extreme.Stump);
        StudioBody.Remove(rig, rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Head));

        List<byte> Tiers() => SEntMan.GetComponent<BodyRigWoundsComponent>(SPlayer).Tiers;
        await Server.WaitAssertion(() =>
        {
            Assert.That(BodyRigRules.Validate(rig.Clone(), BodyRigRules.Limits.Default), Is.Null);
            Fit(rig);
            Assert.That(Tiers()[TorsoOf(rig) * 2], Is.Zero);
            var real = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Head).Single().Id;
            var damage = new DamageSpecifier { DamageDict = { ["Slash"] = 40 } };
            SEntMan.System<DamageableSystem>().SetDamage(real, SEntMan.GetComponent<DamageableComponent>(real), damage);
        });

        await RunTicks(120);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Tiers()[TorsoOf(rig) * 2], Is.EqualTo(2));
            Assert.That(Tiers()[TorsoOf(rig) * 2 + 1], Is.Zero);
        });
    }

    /// <summary>Shoes on many legs hinder no more than shoes on two.</summary>
    [Test]
    public async Task ShoesHinderByTheHumanShare()
    {
        await Server.WaitAssertion(() =>
        {
            var at = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var human = SEntMan.SpawnAttachedTo(PlayerPrototype, at);
            var rig = _human.Clone();
            foreach (var side in new[] { BodyRigSide.Left, BodyRigSide.Right })
            {
                Add(rig, BodyRigKind.Leg, TorsoOf(rig), side);
            }

            Fit(rig, human);
            var legs = SEntMan.GetComponent<BodyComponent>(human).LegEntities;
            Assert.That(legs, Has.Count.EqualTo(4));
            var movement = SEntMan.System<MovementSpeedModifierSystem>();
            var move = SEntMan.GetComponent<MovementSpeedModifierComponent>(human);
            movement.RefreshMovementSpeedModifiers(human);
            var shoes = SEntMan.SpawnAttachedTo("ClothingShoesColorBlack", at);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(human, shoes, "shoes", silent: true, force: true), Is.True);
            movement.RefreshMovementSpeedModifiers(human);
            var sprint = move.SprintSpeedModifier;
            foreach (var leg in legs)
            {
                SEntMan.EnsureComponent<MovementBodyPartHinderedByShoesComponent>(leg).HinderModifier = 0.1f;
            }

            movement.RefreshMovementSpeedModifiers(human);
            Assert.That(move.SprintSpeedModifier, Is.EqualTo(sprint * 0.8f).Within(0.001f));
            SEntMan.DeleteEntity(human);
        });
    }

    /// <summary>A mech takes every hand, however many there are, and gives them back.</summary>
    [Test]
    public async Task MechsTakeEveryHand()
    {
        EntityUid mech = default;
        await Server.WaitAssertion(() =>
        {
            Fit(Make(Extreme.TorsoHands));
            mech = SEntMan.SpawnAttachedTo("MechRipley", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<MechSystem>().TryInsert(mech, SPlayer, SEntMan.GetComponent<MechComponent>(mech)), Is.True);
            Assert.That(Held(), Is.EqualTo(4));
        });

        await RunTicks(5);
        await Server.WaitPost(() => SEntMan.System<MechSystem>().TryEject(mech, SEntMan.GetComponent<MechComponent>(mech)));
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Held(), Is.Zero);
            SEntMan.DeleteEntity(mech);
        });

        int Held()
        {
            return SEntMan.System<SharedHandsSystem>().EnumerateHands(SPlayer)
                .Count(hand => SEntMan.HasComponent<VirtualItemComponent>(hand.HeldEntity));
        }
    }

    /// <summary>All of a body's hands speed up work as much as a human's two would.</summary>
    [Test]
    public async Task ManyHandsCountAsTwo()
    {
        await Server.WaitAssertion(() =>
        {
            float Multiplier()
            {
                foreach (var (hand, _) in _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Hand))
                {
                    SEntMan.EnsureComponent<DoAfterDelayMultiplierComponent>(hand).Multiplier = 0.5f;
                }

                var ev = new GetDoAfterDelayMultiplierEvent();
                SEntMan.EventBus.RaiseLocalEvent(SPlayer, ev);
                return ev.Multiplier;
            }

            // A human's two.
            Fit(_human);
            Assert.That(Hands.Count, Is.EqualTo(2));
            Assert.That(Multiplier(), Is.EqualTo(0.25f).Within(0.001f));
            Fit(Make(Extreme.TorsoHands));
            Assert.That(Hands.Count, Is.EqualTo(4));
            Assert.That(Multiplier(), Is.EqualTo(0.25f).Within(0.001f));
        });
    }

    /// <summary>A better leg that is the only one gains half of what a pair of them would.</summary>
    [Test]
    public async Task OneBetterLegIsHalfAPair()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Make(Extreme.Stump);
            Add(rig, BodyRigKind.Leg, TorsoOf(rig), BodyRigSide.Left);
            Fit(rig);
            var move = SEntMan.GetComponent<MovementSpeedModifierComponent>(SPlayer);
            var plain = move.BaseSprintSpeed;
            var leg = SEntMan.GetComponent<MovementBodyPartComponent>(Body.LegEntities.Single());
            var own = leg.SprintSpeed;
            leg.SprintSpeed = own * 2;
            _bodies.UpdateMovementSpeed(SPlayer, Body);
            Assert.That(move.BaseSprintSpeed, Is.EqualTo(plain * 1.5f).Within(0.01f));

            // A worse one is as bad as it is.
            leg.SprintSpeed = own / 2;
            _bodies.UpdateMovementSpeed(SPlayer, Body);
            Assert.That(move.BaseSprintSpeed, Is.EqualTo(plain / 2).Within(0.01f));
        });
    }

    /// <summary>A hand works on whatever it is, be that on or off, unless it is an arm that is off.</summary>
    [Test]
    public async Task HandsOnWhatIsOffWork([Values] bool arm)
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Make(Extreme.Stump);
            var carrier = Add(rig, arm ? BodyRigKind.Arm : BodyRigKind.Segment, TorsoOf(rig), arm ? BodyRigSide.Left : BodyRigSide.Middle);
            var palm = Add(rig, BodyRigKind.Hand, carrier, BodyRigSide.Left);
            Fit(rig);
            var part = Limbs.Shows[palm];
            var (on, slot) = _bodies.GetParentPartAndSlotOrNull(part)!.Value;
            Assert.That(_bodies.DetachPart(on, slot, part), Is.True);
            Assert.That(Hands.Count, Is.Zero);
            SEntMan.GetComponent<BodyPartComponent>(on).Enabled = false;
            Assert.That(_bodies.AttachPart(on, slot, part), Is.True);
            Assert.That(Hands.Count, Is.EqualTo(arm ? 0 : 1));
        });
    }

    /// <summary>A limb that is put back closes its own stump, and not that of the one like it beside it.</summary>
    [Test]
    public async Task StumpsCloseOneByOne()
    {
        await Server.WaitAssertion(() =>
        {
            Fit(Make(Extreme.LeftArms));
            var wounds = SEntMan.System<WoundSystem>();
            var arms = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).Select(arm => arm.Id).ToList();
            Assert.That(arms, Has.Count.EqualTo(2));
            var on = _bodies.GetParentPartOrNull(arms[0])!.Value;
            var slots = arms.ConvertAll(arm => _bodies.GetParentPartAndSlotOrNull(arm)!.Value.Slot);
            foreach (var arm in arms)
            {
                Assert.That(SEntMan.System<AmputationSystem>().TryAmputate(SPlayer, arm), Is.True);
            }

            List<string> Stumps() => wounds.GetWounds(on)
                .Where(wound => SEntMan.HasComponent<WolfmedStumpComponent>(wound))
                .Select(wound => SEntMan.GetComponent<WolfmedStumpComponent>(wound).Slot)
                .ToList();

            Assert.That(Stumps(), Is.EquivalentTo(slots));
            Assert.That(_bodies.AttachPart(on, slots[1], arms[1]), Is.True);
            Assert.That(Stumps(), Is.EqualTo(new[] { slots[0] }));
            SEntMan.System<WolfmedStumpTagSystem>().CloseStumps(SPlayer, arms[1]);
            Assert.That(Stumps(), Is.EqualTo(new[] { slots[0] }), "With no stump of its own it closes none.");
        });
    }

    /// <summary>A limb that comes off shows what it looked like on the body, until it is put back.</summary>
    [Test]
    public async Task CutLimbsLookLikeThemselves()
    {
        var client = CEntMan.System<ClientBodyRigSystem>();
        var rig = Make(Extreme.LeftArms);
        await Client.WaitPost(() => client.Remember(ServerBodyRigSystem.Hash(rig), rig));
        EntityUid arm = default, on = default;
        var slot = string.Empty;
        await Server.WaitAssertion(() =>
        {
            Fit(rig);
            arm = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).First().Id;
            (on, slot) = _bodies.GetParentPartAndSlotOrNull(arm)!.Value;
            Assert.That(_bodies.DetachPart(on, slot, arm), Is.True);
            var severed = SEntMan.GetComponent<BodyRigSeveredComponent>(arm);
            var hand = rig.Parts.FindIndex(part => part.Parent == severed.Part);
            Assert.That(severed.Present, Is.EqualTo(1UL << severed.Part), "Its hand comes off by itself.");
            var dropped = SEntMan.EntityQuery<BodyRigSeveredComponent>().Where(limb => limb.Part == hand).ToList();
            Assert.That(dropped, Has.Count.EqualTo(1));
            Assert.That(dropped[0].Present, Is.EqualTo(1UL << hand));
            SEntMan.System<SharedTransformSystem>().SetCoordinates(arm, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
        });

        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(CEntMan.GetEntity(SEntMan.GetNetEntity(arm)));
            Assert.That(sprite.LayerMapTryGet("wg-body-rig-severed", out var own), Is.True);
            Assert.That(sprite.AllLayers.Count(layer => layer.Visible), Is.EqualTo(1));
            Assert.That(sprite[own].Visible, Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(_bodies.AttachPart(on, slot, arm), Is.True);
            Assert.That(SEntMan.HasComponent<BodyRigSeveredComponent>(arm), Is.False);
        });
    }

    /// <summary>A body that is blocked goes from those who see it, and comes back once it isn't blocked any more.</summary>
    [Test]
    public async Task UnblockedBodiesComeBack()
    {
        var client = CEntMan.System<ClientBodyRigSystem>();
        var server = SEntMan.System<ServerBodyRigSystem>();
        var rig = Make(Extreme.Tail);
        await Client.WaitPost(() => client.Save(0, "Blocked and back", rig, null));
        for (var i = 0; i < 80 && client.Library?.Any(entry => entry.Name == "Blocked and back") != true; i++)
        {
            await RunTicks(5);
        }

        var saved = client.Library!.Single(entry => entry.Name == "Blocked and back");
        async Task<bool> Seen()
        {
            var seen = false;
            for (var i = 0; i < 40 && !seen; i++)
            {
                await Client.WaitPost(() => seen = client.TryGetBody(saved.Hash, out _));
                await RunTicks(5);
            }

            return seen;
        }

        async Task Block(bool blocked)
        {
            Task<bool?> done = null;
            await Server.WaitPost(() => done = server.TrySetBlocked(saved.Hash, blocked, "test"));
            for (var i = 0; i < 80 && !done!.IsCompleted; i++)
            {
                await RunTicks(5);
            }

            Assert.That(done!.IsCompleted, Is.True);
            Assert.That(await done, Is.True);
            await RunTicks(10);
        }

        Assert.That(await Seen(), Is.True);
        await Block(true);
        await Client.WaitAssertion(() =>
        {
            Assert.That(client.TryGetBody(saved.Hash, out _), Is.False);
            Assert.That(client.IsMissing(saved.Hash), Is.True);
        });
        await Block(false);
        Assert.That(await Seen(), Is.True, "It is only seen again after a restart.");
        await Client.WaitPost(() => client.Delete(saved.Id));
        await RunTicks(10);
    }
}
