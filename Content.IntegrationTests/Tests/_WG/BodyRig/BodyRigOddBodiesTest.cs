using Content.Client._WG.CharacterStudio;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Station.Systems;
using Content.Server._WG.BodyRig;
using Content.Server._WG.Synthetics;
using Content.Server._WG.Wolfmed.Wounds;
using Content.Shared.Armor;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Disposal.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Preferences;
using Content.Shared.Rejuvenate;
using Content.Shared._Onyx.Targeting;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.LimbTargeting;
using Content.Shared._WG.Synthetics;
using Content.Shared._WG.Wolfmed.Armor;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Wounds;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using System.Collections.Generic;
using System.Linq;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>Systems made for a body of two arms and two legs, on custom bodies that are something else.</summary>
[TestOf(typeof(ServerBodyRigSystem))]
public sealed class BodyRigOddBodiesTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private BodyRigData _human = default!;
    private SharedBodySystem _bodies = default!;

    public override async Task Setup()
    {
        await base.Setup();
        _bodies = SEntMan.System<SharedBodySystem>();
        await Client.WaitPost(() => _human = CEntMan.System<ClientBodyRigSystem>().Template("Human", Sex.Male)!);
        Assert.That(_human, Is.Not.Null, "The client couldn't read the human art.");
    }

    private void Fit(BodyRigData rig, EntityUid? on = null)
    {
        var uid = on ?? SPlayer;
        var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(uid);
        humanoid.BodyRig = ServerBodyRigSystem.Hash(rig);
        SEntMan.Dirty(uid, humanoid);
        SEntMan.System<ServerBodyRigSystem>().FitLimbs(uid, humanoid.BodyRig, rig);
    }

    /// <summary>The human with another part like one of its own, on it.</summary>
    private static int Add(BodyRigData rig, BodyRigKind kind, int parent)
    {
        rig.Parts.Add(new BodyRigPart
        {
            Name = $"{kind} {rig.Parts.Count}",
            Kind = kind,
            Parent = parent,
            Pixels = (byte[]) rig.Parts[0].Pixels.Clone(),
        });

        return rig.Parts.Count - 1;
    }

    /// <summary>The human without its arms and hands.</summary>
    private BodyRigData Armless()
    {
        var rig = _human.Clone();
        for (var i = rig.Parts.Count - 1; i >= 0; i--)
        {
            if (rig.Parts[i].Kind is BodyRigKind.Arm or BodyRigKind.Hand)
                StudioBody.Remove(rig, i);
        }

        Assert.That(BodyRigRules.Validate(rig.Clone(), BodyRigRules.Limits.Default), Is.Null);
        return rig;
    }

    /// <summary>The human without its legs and feet, which are its last limbs.</summary>
    private BodyRigData Legless()
    {
        var rig = _human.Clone();
        rig.Parts.RemoveAll(p => p.Kind == BodyRigKind.Foot);
        rig.Parts.RemoveAll(p => p.Kind == BodyRigKind.Leg);
        Assert.That(BodyRigRules.Count(rig, BodyRigAbility.Moves), Is.Zero);
        Assert.That(BodyRigRules.Validate(rig.Clone(), BodyRigRules.Limits.Default), Is.Null);
        return rig;
    }

    private float Sprint => SEntMan.GetComponent<MovementSpeedModifierComponent>(SPlayer).CurrentSprintSpeed;

    private EntityUid Only(BodyPartType type) => _bodies.GetBodyChildrenOfType(SPlayer, type).Single().Id;

    /// <summary>A foot a leg is drawn on, and a hand an arm is, aren't put on that leg or arm.</summary>
    [Test]
    public async Task NothingHangsFromItself()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = _human.Clone();
            foreach (var side in new[] { BodyRigSide.Left, BodyRigSide.Right })
            {
                foreach (var (end, limb) in new[] { (BodyRigKind.Foot, BodyRigKind.Leg), (BodyRigKind.Hand, BodyRigKind.Arm) })
                {
                    var first = rig.Parts.FindIndex(p => p.Kind == end && p.Side == side);
                    var second = rig.Parts.FindIndex(p => p.Kind == limb && p.Side == side);
                    rig.Parts[first].Parent = 0;
                    rig.Parts[second].Parent = first;
                }
            }

            Assert.That(BodyRigRules.Validate(rig.Clone(), BodyRigRules.Limits.Default), Is.Null);
            foreach (var body in new[] { rig, _human.Clone(), rig })
            {
                Fit(body);
                var limbs = SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer);
                Assert.That(limbs.Shows, Has.Count.EqualTo(limbs.Parts.Count));
                for (var i = 0; i < body.Parts.Count; i++)
                {
                    if (body.Parts[i].Kind is not (BodyRigKind.Arm or BodyRigKind.Hand or BodyRigKind.Leg or BodyRigKind.Foot))
                        continue;

                    Assert.That(_bodies.BodyHasChild(SPlayer, limbs.Shows[i]), Is.True, body.Parts[i].Name);
                    Assert.That(_bodies.GetParentPartOrNull(limbs.Shows[i]), Is.EqualTo(limbs.Shows[body.Parts[i].Parent]), body.Parts[i].Name);
                }
            }

            // Refused before anything is taken off.
            var arm = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).First().Id;
            var hand = _bodies.GetParentPartOrNull(arm)!.Value;
            Assert.That(_bodies.WgMovePart(hand, arm, "left hand 9"), Is.False);
            Assert.That(_bodies.BodyHasChild(SPlayer, hand), Is.True);
        });
    }

    /// <summary>What was drawn on the species' body shows again when the custom one is taken off.</summary>
    [Test]
    public async Task WoundsShowWhenTheBodyComesOff()
    {
        var client = CEntMan.System<ClientBodyRigSystem>();
        var hash = ServerBodyRigSystem.Hash(_human);
        await Server.WaitPost(() =>
        {
            var slash = new DamageSpecifier(Server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Slash"), 40);
            SEntMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(SPlayer, Only(BodyPartType.Torso), slash, ignoreResistances: true);
        });
        await RunTicks(30);

        HashSet<string> Shown()
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            return new[] { "ChestBrute", "WolfmedWoundChest" }
                .Where(key => sprite.LayerMapTryGet(key, out var index) && sprite[index].Visible)
                .ToHashSet();
        }

        var before = new HashSet<string>();
        await Client.WaitPost(() => before = Shown());
        Assert.That(before, Is.Not.Empty, "The wound isn't drawn at all.");
        await Client.WaitPost(() => client.Remember(hash, _human));
        await Server.WaitPost(() => Fit(_human));
        await RunTicks(30);
        await Client.WaitAssertion(() =>
        {
            Assert.That(client.IsWorn(CPlayer), Is.True);
            Assert.That(Shown(), Is.Empty);
        });

        // Here only, as more damage would draw the wound anew by itself.
        await Client.WaitAssertion(() =>
        {
            CEntMan.GetComponent<HumanoidAppearanceComponent>(CPlayer).BodyRig = null;
            client.Refresh(CPlayer);
            Assert.That(client.IsWorn(CPlayer), Is.False);
            Assert.That(Shown(), Is.SupersetOf(before));
        });
    }

    /// <summary>Feet a custom body never had don't slow it; one it loses does, until it is back.</summary>
    [Test]
    public async Task OnlyLostFeetSlow()
    {
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<MovementSpeedModifierSystem>().RefreshMovementSpeedModifiers(SPlayer);
            var full = Sprint;

            var footless = _human.Clone();
            footless.Parts.RemoveAll(p => p.Kind == BodyRigKind.Foot);
            Fit(footless);
            Assert.That(Sprint, Is.EqualTo(full).Within(0.01f), "Without feet.");

            var four = _human.Clone();
            foreach (var leg in _human.Parts.Where(p => p.Kind == BodyRigKind.Leg))
            {
                four.Parts.Add(leg.Clone());
                var foot = _human.Parts.First(p => p.Kind == BodyRigKind.Foot && p.Side == leg.Side).Clone();
                foot.Parent = four.Parts.Count - 1;
                four.Parts.Add(foot);
            }

            Fit(four);
            Assert.That(Sprint, Is.EqualTo(full).Within(0.01f), "On four legs.");

            SEntMan.DeleteEntity(_bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Foot).First().Id);
            Assert.That(Sprint, Is.LessThan(full), "With a foot lost.");

            SEntMan.EventBus.RaiseLocalEvent(SPlayer, new RejuvenateEvent());
            Assert.That(Sprint, Is.EqualTo(full).Within(0.01f), "Rejuvenated.");
        });
    }

    /// <summary>Rejuvenation leaves the hands of arms that hang from elsewhere, and what they hold, and restores lost ones.</summary>
    [TestCase(BodyRigKind.Segment)]
    [TestCase(BodyRigKind.Tail)]
    public async Task RejuvenationKeepsHands(BodyRigKind kind)
    {
        await Server.WaitAssertion(() =>
        {
            var rig = _human.Clone();
            var on = Add(rig, kind, 0);
            foreach (var arm in rig.Parts.Where(p => p.Kind == BodyRigKind.Arm))
            {
                arm.Parent = on;
            }

            Fit(rig);
            var hands = SEntMan.GetComponent<HandsComponent>(SPlayer);
            Assert.That(hands.Count, Is.EqualTo(2));
            var item = SEntMan.SpawnAttachedTo("Crowbar", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            var held = SEntMan.System<SharedHandsSystem>();
            Assert.That(held.TryPickupAnyHand(SPlayer, item), Is.True);
            var parts = _bodies.GetBodyChildren(SPlayer).Select(p => p.Id).ToList();

            SEntMan.EventBus.RaiseLocalEvent(SPlayer, new RejuvenateEvent());
            Assert.Multiple(() =>
            {
                Assert.That(hands.Count, Is.EqualTo(2));
                Assert.That(held.IsHolding(SPlayer, item), Is.True);
                Assert.That(_bodies.GetBodyChildren(SPlayer).Select(p => p.Id), Is.EquivalentTo(parts), "An intact body was changed.");
            });

            SEntMan.DeleteEntity(_bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).First().Id);
            Assert.That(hands.Count, Is.EqualTo(1));
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, new RejuvenateEvent());
            Assert.Multiple(() =>
            {
                Assert.That(hands.Count, Is.EqualTo(2), "A lost arm's hand.");
                Assert.That(_bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).Select(a => _bodies.GetParentPartOrNull(a.Id)),
                    Is.All.EqualTo(_bodies.GetBodyChildrenOfType(SPlayer, kind == BodyRigKind.Tail ? BodyPartType.Tail : BodyPartType.Segment).Single().Id));
            });
        });
    }

    /// <summary>A body with no hands buckles itself in and out and leaves disposal units; a fully cuffed one doesn't buckle.</summary>
    [Test]
    public async Task HandlessGetOnAndOut()
    {
        var buckle = SEntMan.System<SharedBuckleSystem>();
        EntityUid chair = default;
        await Server.WaitAssertion(() =>
        {
            chair = SEntMan.SpawnAttachedTo("Chair", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            var cuffs = SEntMan.SpawnAttachedTo("Handcuffs", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            var cuffable = SEntMan.System<SharedCuffableSystem>();
            Assert.That(cuffable.TryAddNewCuffs(SPlayer, SPlayer, cuffs), Is.True);
            Assert.That(buckle.TryBuckle(SPlayer, SPlayer, chair), Is.False, "Cuffed.");
            cuffable.Uncuff(SPlayer, SPlayer, cuffs);

            Fit(Armless());
            Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.Zero);
            Assert.That(buckle.TryBuckle(SPlayer, SPlayer, chair), Is.True);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(buckle.TryUnbuckle(SPlayer, SPlayer), Is.True);

            SEntMan.DeleteEntity(chair);
            var unit = SEntMan.SpawnAttachedTo("DisposalUnit", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            var comp = SEntMan.GetComponent<DisposalUnitComponent>(unit);
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.Insert(SPlayer, comp.Container), Is.True);

            var move = new ContainerRelayMovementEntityEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(unit, ref move);
            Assert.That(comp.Container.ContainedEntities, Is.Empty);
        });
    }

    /// <summary>Armour for the torso protects a tail and a segment; a helmet doesn't.</summary>
    [Test]
    public async Task TorsoArmorCoversTailsAndSegments()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            ArmorComponent Armor(string id)
            {
                Assert.That(prototypes.Index<EntityPrototype>(id).TryComp(out ArmorComponent armor, SEntMan.ComponentFactory), Is.True);
                return armor!;
            }

            foreach (var type in new[] { BodyPartType.Tail, BodyPartType.Segment })
            {
                Assert.That(WolfmedPartArmorSystem.Covers(Armor("ClothingOuterArmorBasic"), type, BodyPartSymmetry.None), Is.True);
                Assert.That(WolfmedPartArmorSystem.Covers(Armor("ClothingHeadHelmetBasic"), type, BodyPartSymmetry.None), Is.False);
            }
        });
    }

    /// <summary>A tail is cut off rather than destroyed, and an artery in it or in a segment can be tied off, unless the head is on it.</summary>
    [Test]
    public async Task TailsComeOffAndAreTied()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = _human.Clone();
            Add(rig, BodyRigKind.Tail, 0);
            var segment = Add(rig, BodyRigKind.Segment, 0);
            Fit(rig);

            var traits = SEntMan.System<WolfmedWoundTraitSystem>();
            var wounds = SEntMan.System<WoundSystem>();
            bool Ties(EntityUid part)
            {
                wounds.CreateOrMergeWound(part, "WGWolfmedArterialBleedWound", 30);
                return wounds.GetWounds(part).Where(w => w.Comp.Prototype == "WGWolfmedArterialBleedWound")
                    .All(w => traits.CanTourniquet(w.Owner, part));
            }

            Assert.That(Ties(Only(BodyPartType.Tail)), Is.True);
            Assert.That(Ties(Only(BodyPartType.Segment)), Is.True);

            rig = rig.Clone();
            rig.Parts[rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Head)].Parent = segment;
            Fit(rig);
            Assert.That(Ties(Only(BodyPartType.Segment)), Is.False, "It can't be tied like a neck.");

            var tail = Only(BodyPartType.Tail);
            var slash = new DamageSpecifier(Server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Slash"), 30);
            var attacker = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            for (var i = 0; i < 20 && _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Tail).Any(); i++)
            {
                SEntMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(SPlayer, tail, slash, attacker, ignoreResistances: true);
            }

            Assert.That(_bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Tail), Is.Empty);
            Assert.That(SEntMan.EntityExists(tail) && !SEntMan.IsQueuedForDeletion(tail), Is.True, "The tail was destroyed.");
        });
    }

    /// <summary>Injuries of a tail slow walking if it carries the body, and work with what it holds. A splint goes on it.</summary>
    [TestCase(BodyRigKind.Tail)]
    [TestCase(BodyRigKind.Segment)]
    [TestCase(BodyRigKind.Arm)]
    public async Task InjuriesOfAnyPartCount(BodyRigKind kind)
    {
        await Server.WaitAssertion(() =>
        {
            var rig = _human.Clone();
            var limb = Add(rig, kind, 0);
            rig.Parts[limb].Abilities = BodyRigAbility.Holds | BodyRigAbility.Moves;
            rig.Parts[limb].Side = BodyRigSide.Middle;
            var idle = Add(rig, BodyRigKind.Tail, 0);
            Fit(rig);

            var limbs = SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer);
            var wounds = SEntMan.System<WoundSystem>();
            var fractures = SEntMan.System<WoundFractureSystem>();
            var effects = SEntMan.System<FractureEffectSystem>();
            var traits = SEntMan.System<WolfmedWoundTraitSystem>();
            var movement = SEntMan.System<MovementSpeedModifierSystem>();
            var hands = SEntMan.System<SharedHandsSystem>();
            var at = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            float Speed()
            {
                movement.RefreshMovementSpeedModifiers(SPlayer);
                return SEntMan.GetComponent<MovementSpeedModifierComponent>(SPlayer).WalkSpeedModifier;
            }

            var held = SEntMan.SpawnAttachedTo("Crowbar", at);
            var other = SEntMan.SpawnAttachedTo("Crowbar", at);
            var comp = SEntMan.GetComponent<HandsComponent>(SPlayer);
            var slot = SharedBodySystem.GetPartSlotContainerId(SEntMan.GetComponent<BodyPartComponent>(limbs.Shows[limb]).ParentSlot!.Value.Id);
            Assert.That(hands.TryPickup(SPlayer, held, comp.Hands[slot], checkActionBlocker: false, animate: false), Is.True);
            Assert.That(hands.TryPickup(SPlayer, other, comp.Hands.Values.First(h => h.Name != slot && h.IsEmpty), checkActionBlocker: false, animate: false), Is.True);

            var whole = Speed();
            Assert.That(whole, Is.GreaterThan(0f));
            foreach (var part in new[] { limbs.Shows[idle], limbs.Shows[limb] })
            {
                wounds.CreateOrMergeWound(part, "WGWolfmedTendonCutWound", 40);
                Assert.That(traits.TryGetLimbPenalty(part, true, out var penalty), Is.True);
                if (part == limbs.Shows[idle])
                {
                    Assert.That(Speed(), Is.EqualTo(whole).Within(0.001f), "A tail that does nothing is hurt.");
                    Assert.That(traits.GetBodyLimbPenalty(SPlayer, true, out _), Is.EqualTo(1f));
                    continue;
                }

                Assert.Multiple(() =>
                {
                    Assert.That(Speed(), Is.EqualTo(whole * (1f - (1f - penalty) * 0.5f)).Within(0.001f), "It counts as a leg does.");
                    Assert.That(traits.GetBodyLimbPenalty(SPlayer, true, out _), Is.EqualTo(penalty));
                    Assert.That(traits.GetBodyLimbPenalty(SPlayer, false, out _), Is.GreaterThan(1f));
                    Assert.That(effects.GetDurationMultiplier(SPlayer, held), Is.GreaterThan(1.05f));
                    Assert.That(effects.GetDurationMultiplier(SPlayer, other), Is.EqualTo(1f).Within(0.001f), "The other hands are whole.");
                });
            }

            // It breaks, and is splinted.
            var blunt = new DamageSpecifier(Server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt"), 60);
            Assert.That(SEntMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(SPlayer, limbs.Shows[limb], blunt, ignoreResistances: true), Is.True);
            Assert.That(fractures.GetFracture(limbs.Shows[limb]), Is.Not.Null);
            var splint = SEntMan.SpawnAttachedTo("WGWolfmedSplint", at);
            Assert.That(SEntMan.System<WolfmedSplintSystem>().CanApply((splint, SEntMan.GetComponent<WolfmedSplintComponent>(splint)), limbs.Shows[limb]),
                Is.EqualTo(WolfmedSplintRefusal.None));
        });
    }

    /// <summary>An arm's injury slows work with its own hand, not with another arm's of that side.</summary>
    [Test]
    public async Task InjuriesSlowTheirOwnHand()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = _human.Clone();
            var arm = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Arm && p.Side == BodyRigSide.Left);
            var hand = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Hand && p.Side == BodyRigSide.Left);
            rig.Parts[hand].Parent = arm;
            var arm2 = Add(rig, BodyRigKind.Arm, 0);
            var hand2 = Add(rig, BodyRigKind.Hand, arm2);
            rig.Parts[arm2].Side = rig.Parts[hand2].Side = BodyRigSide.Left;
            Fit(rig);

            var limbs = SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer);
            var hands = SEntMan.System<SharedHandsSystem>();
            var comp = SEntMan.GetComponent<HandsComponent>(SPlayer);
            var items = new List<EntityUid>();
            foreach (var part in new[] { hand, hand2 })
            {
                var item = SEntMan.SpawnAttachedTo("Crowbar", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
                var slot = SEntMan.GetComponent<BodyPartComponent>(limbs.Shows[part]).ParentSlot!.Value.Id;
                Assert.That(hands.TryPickup(SPlayer, item, comp.Hands[SharedBodySystem.GetPartSlotContainerId(slot)], checkActionBlocker: false, animate: false), Is.True);
                items.Add(item);
            }

            SEntMan.System<WoundSystem>().CreateOrMergeWound(limbs.Shows[arm2], "WGWolfmedTendonCutWound", 40);
            var effects = SEntMan.System<FractureEffectSystem>();
            Assert.That(effects.GetDurationMultiplier(SPlayer, items[0]), Is.EqualTo(1f).Within(0.001f));
            Assert.That(effects.GetDurationMultiplier(SPlayer, items[1]), Is.GreaterThan(1.05f));
        });
    }

    /// <summary>A slime's tail has no bones, as the rest of it.</summary>
    [Test]
    public async Task TailsOfBonelessBodiesDontBreak()
    {
        await Server.WaitAssertion(() =>
        {
            var slime = SEntMan.SpawnAttachedTo("MobSlimePerson", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            var rig = _human.Clone();
            Add(rig, BodyRigKind.Tail, 0);
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(slime, ServerBodyRigSystem.Hash(rig), rig);
            var tail = _bodies.GetBodyChildrenOfType(slime, BodyPartType.Tail).Single().Id;
            Assert.That(SEntMan.GetComponent<Content.Shared._WG.Wolfmed.Body.WolfmedBodyPartComponent>(tail).FractureProfile, Is.Null);
        });
    }

    /// <summary>Who loses all hands in cuffs loses the cuffs too, and is no longer held by them.</summary>
    [Test]
    public async Task LostHandsFreeFromCuffs()
    {
        await Server.WaitAssertion(() =>
        {
            var cuffs = SEntMan.SpawnAttachedTo("Handcuffs", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<SharedCuffableSystem>().TryAddNewCuffs(SPlayer, SPlayer, cuffs), Is.True);
            var cuffable = SEntMan.GetComponent<CuffableComponent>(SPlayer);
            Assert.That(cuffable.CanStillInteract, Is.False);

            foreach (var (arm, _) in _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).ToList())
            {
                SEntMan.DeleteEntity(arm);
            }

            Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.Zero);
            Assert.That(cuffable.CuffedHandCount, Is.Zero);
            Assert.That(cuffable.CanStillInteract, Is.True);
        });
    }

    /// <summary>Gloves need something that holds and shoes something to stand on, be it hands and feet or not. Force needs neither.</summary>
    [Test]
    public async Task NoGlovesWithoutHands()
    {
        await Server.WaitAssertion(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();
            var at = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var gloves = SEntMan.SpawnAttachedTo("ClothingHandsGlovesColorBlack", at);
            var shoes = SEntMan.SpawnAttachedTo("ClothingShoesColorBlack", at);
            bool Fits(EntityUid item, string slot)
            {
                foreach (var worn in new[] { "gloves", "shoes" })
                {
                    inventory.TryUnequip(SPlayer, worn, true, true);
                }

                return inventory.CanEquip(SPlayer, SPlayer, item, slot, out _);
            }

            Fit(_human.Clone());
            Assert.That(Fits(gloves, "gloves"), Is.True);
            Assert.That(Fits(shoes, "shoes"), Is.True);

            Fit(Armless());
            Assert.That(Fits(gloves, "gloves"), Is.False);
            Assert.That(Fits(shoes, "shoes"), Is.True);

            var footless = _human.Clone();
            footless.Parts.RemoveAll(p => p.Kind == BodyRigKind.Foot);
            Fit(footless);
            Assert.That(Fits(gloves, "gloves"), Is.True);
            Assert.That(Fits(shoes, "shoes"), Is.True, "Hooves are shod.");

            var grasping = Armless();
            grasping.Parts[Add(grasping, BodyRigKind.Tail, 0)].Abilities = BodyRigAbility.Holds;
            Fit(grasping);
            Assert.That(Fits(gloves, "gloves"), Is.True, "What holds items takes gloves.");

            Fit(Legless());
            Assert.That(Fits(gloves, "gloves"), Is.True);
            Assert.That(Fits(shoes, "shoes"), Is.False);

            // A modsuit's boots have to go on for it to seal.
            Assert.That(inventory.TryEquip(SPlayer, shoes, "shoes", silent: true, force: true), Is.True);
        });
    }

    /// <summary>A body that nothing carries is slower than one with legs, until it has some again.</summary>
    [Test]
    public async Task LeglessIsSlower()
    {
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<MovementSpeedModifierSystem>();
            system.RefreshMovementSpeedModifiers(SPlayer);
            var full = Sprint;
            var share = Server.CfgMan.GetCVar(BodyRigCVars.LeglessSpeed);
            Assert.That(share, Is.LessThan(1f));

            for (var i = 0; i < 2; i++)
            {
                Fit(Legless());
                Assert.That(Sprint, Is.EqualTo(full * share).Within(0.01f), "Fitted again it is no slower still.");
            }

            Fit(_human.Clone());
            Assert.That(Sprint, Is.EqualTo(full).Within(0.01f));
        });
    }

    /// <summary>With its legs gone, a body drags itself on what it holds items with, but not on a tail that holds nothing.</summary>
    [Test]
    public async Task GraspingTailsDrag([Values] bool grasps)
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Armless();
            var tail = Add(rig, BodyRigKind.Tail, 0);
            rig.Parts[tail].Abilities = grasps ? BodyRigAbility.Holds : BodyRigAbility.None;
            Fit(rig);
            foreach (var (leg, _) in _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Leg).ToList())
            {
                SEntMan.DeleteEntity(leg);
            }

            SEntMan.EnsureComponent<WolfmedDownedComponent>(SPlayer);
            var floor = new WolfmedSpeedFloorEvent(1f, 1f, 0f, 0f);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref floor);
            Assert.That(floor.Sprint, grasps ? Is.GreaterThan(0f) : Is.Zero);
        });
    }

    /// <summary>Spare limbs take nothing of a blast from the torso.</summary>
    [Test]
    public async Task SpareLimbsShieldNothing()
    {
        await Server.WaitAssertion(() =>
        {
            float Torso(BodyRigData rig)
            {
                Fit(rig);
                foreach (var (part, _) in _bodies.GetBodyChildren(SPlayer))
                {
                    SEntMan.System<DamageableSystem>().SetAllDamage(part, SEntMan.GetComponent<DamageableComponent>(part), 0);
                }

                var slash = new DamageSpecifier(Server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Slash"), 34);
                SEntMan.System<WoundDamageRoutingSystem>().TryApplyDistributedDamage(SPlayer, slash, TargetBodyPart.All,
                    DamageDistribution.SplitByPartWeight, ignoreResistances: true);
                return SEntMan.GetComponent<DamageableComponent>(Only(BodyPartType.Torso)).TotalDamage.Float();
            }

            var human = Torso(_human.Clone());
            Assert.That(human, Is.GreaterThan(1f));

            var spare = _human.Clone();
            while (spare.Parts.Count < BodyRigRules.MaxPartsCap)
            {
                Add(spare, BodyRigKind.Arm, 0);
            }

            Assert.That(Torso(spare), Is.EqualTo(human).Within(0.1f));
        });
    }

    /// <summary>One pair of cuffs binds three or four hands, stays on when one of them goes, and comes off whole.</summary>
    [Test]
    public async Task OnePairBindsEveryHand([Values(1, 2)] int tails)
    {
        await Server.WaitAssertion(() =>
        {
            var rig = _human.Clone();
            for (var i = 0; i < tails; i++)
            {
                rig.Parts[Add(rig, BodyRigKind.Tail, 0)].Abilities = BodyRigAbility.Holds;
            }

            Fit(rig);
            var hands = SEntMan.GetComponent<HandsComponent>(SPlayer);
            Assert.That(hands.Count, Is.EqualTo(2 + tails));
            var at = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var held = SEntMan.SpawnAttachedTo("Crowbar", at);
            var inHands = SEntMan.System<SharedHandsSystem>();
            Assert.That(inHands.TryPickup(SPlayer, held, hands.Hands.Values.Last(), checkActionBlocker: false), Is.True);

            var system = SEntMan.System<SharedCuffableSystem>();
            var cuffs = SEntMan.SpawnAttachedTo("Handcuffs", at);
            var more = SEntMan.SpawnAttachedTo("Handcuffs", at);
            var cuffable = SEntMan.GetComponent<CuffableComponent>(SPlayer);
            Assert.That(system.TryAddNewCuffs(SPlayer, SPlayer, cuffs), Is.True);
            typeof(HandcuffComponent).GetField(nameof(HandcuffComponent.Used))!.SetValue(SEntMan.GetComponent<HandcuffComponent>(cuffs), true);
            Assert.That(cuffable.CanStillInteract, Is.False);
            Assert.That(system.IsCuffed((SPlayer, cuffable)), Is.True);
            Assert.That(hands.Hands.Values.Any(hand => hand.HeldEntity == held), Is.False, "It let go of what it held.");
            Assert.That(system.TryAddNewCuffs(SPlayer, SPlayer, more), Is.False, "A second pair has nothing to bind.");

            SEntMan.DeleteEntity(_bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Tail).First().Id);
            Assert.That(hands.Count, Is.EqualTo(1 + tails));
            Assert.That(cuffable.CuffedHandCount, Is.EqualTo(2), "Losing a hand of several doesn't free it.");
            Assert.That(cuffable.CanStillInteract, Is.False);

            system.Uncuff(SPlayer, null, cuffs);
            Assert.That(cuffable.CuffedHandCount, Is.Zero);
            Assert.That(cuffable.CanStillInteract, Is.True);
        });

        await RunTicks(5);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Hands.Values.Select(hand => hand.HeldEntity), Has.All.Null));
    }

    /// <summary>A pair of cuffs stays on the last hand of a custom body, and falls off with it.</summary>
    [Test]
    public async Task CuffsStayOnTheLastHand()
    {
        await Server.WaitAssertion(() =>
        {
            Fit(_human.Clone());
            var hands = SEntMan.GetComponent<HandsComponent>(SPlayer);
            var cuffs = SEntMan.SpawnAttachedTo("Handcuffs", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<SharedCuffableSystem>().TryAddNewCuffs(SPlayer, SPlayer, cuffs), Is.True);
            var cuffable = SEntMan.GetComponent<CuffableComponent>(SPlayer);

            var arms = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).Select(arm => arm.Id).ToList();
            SEntMan.DeleteEntity(arms[0]);
            Assert.That(hands.Count, Is.EqualTo(1));
            Assert.That(cuffable.CuffedHandCount, Is.EqualTo(2), "The hand that is left is still bound.");
            Assert.That(cuffable.CanStillInteract, Is.False);

            SEntMan.DeleteEntity(arms[1]);
            Assert.That(hands.Count, Is.Zero);
            Assert.That(cuffable.CuffedHandCount, Is.Zero);
            Assert.That(cuffable.CanStillInteract, Is.True);
        });
    }

    /// <summary>Something hot burns the hand that touched it, though another is first on its side or it is a tail.</summary>
    [Test]
    public async Task BurnsLandOnTheHandUsed()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = _human.Clone();
            var arm = Add(rig, BodyRigKind.Arm, 0);
            var hand = Add(rig, BodyRigKind.Hand, arm);
            rig.Parts[arm].Side = rig.Parts[hand].Side = BodyRigSide.Left;
            var tail = Add(rig, BodyRigKind.Tail, 0);
            rig.Parts[tail].Abilities = BodyRigAbility.Holds;
            rig.Parts[tail].Side = BodyRigSide.Middle;
            Fit(rig);

            var limbs = SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer);
            var comp = SEntMan.GetComponent<HandsComponent>(SPlayer);
            var hot = SEntMan.SpawnAttachedTo("Chair", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            var burns = SEntMan.AddComponent<DamageOnInteractComponent>(hot);
            burns.Damage = new DamageSpecifier(Server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Heat"), 5);
            SEntMan.System<DamageOnInteractSystem>().SetIsDamageActiveTo((hot, burns), true);

            float Hurt(EntityUid part) => SEntMan.GetComponent<DamageableComponent>(part).TotalDamage.Float();
            foreach (var used in new[] { hand, tail })
            {
                var part = limbs.Shows[used];
                var slot = SharedBodySystem.GetPartSlotContainerId(SEntMan.GetComponent<BodyPartComponent>(part).ParentSlot!.Value.Id);
                SEntMan.System<SharedHandsSystem>().SetActiveHand(SPlayer, comp.Hands[slot]);
                Assert.That(SEntMan.System<WoundDamageRoutingSystem>().TryGetActiveHandPart(SPlayer, out var found), Is.True);
                Assert.That(found, Is.EqualTo(part), rig.Parts[used].Name);

                var others = _bodies.GetBodyChildren(SPlayer).Where(other => other.Id != part).Sum(other => Hurt(other.Id));
                var before = Hurt(part);
                SEntMan.EventBus.RaiseLocalEvent(hot, new InteractHandEvent(SPlayer, hot));
                Assert.That(Hurt(part), Is.GreaterThan(before), rig.Parts[used].Name);
                Assert.That(_bodies.GetBodyChildren(SPlayer).Where(other => other.Id != part).Sum(other => Hurt(other.Id)),
                    Is.EqualTo(others).Within(0.001f), rig.Parts[used].Name);
            }
        });
    }

    /// <summary>Gloves stay on while anything holds items and shoes while anything carries the body, and go with the last.</summary>
    [Test]
    public async Task WornGoesWithTheLastToHoldOrCarry()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = _human.Clone();
            rig.Parts[Add(rig, BodyRigKind.Tail, 0)].Abilities = BodyRigAbility.Holds | BodyRigAbility.Moves;
            Fit(rig);

            var inventory = SEntMan.System<InventorySystem>();
            var at = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            Assert.That(inventory.TryEquip(SPlayer, SEntMan.SpawnAttachedTo("ClothingHandsGlovesColorBlack", at), "gloves", silent: true, force: true), Is.True);
            Assert.That(inventory.TryEquip(SPlayer, SEntMan.SpawnAttachedTo("ClothingShoesColorBlack", at), "shoes", silent: true, force: true), Is.True);
            bool Worn(string slot) => inventory.TryGetSlotEntity(SPlayer, slot, out _);
            void CutOff(BodyPartType type)
            {
                foreach (var (part, _) in _bodies.GetBodyChildrenOfType(SPlayer, type).ToList())
                {
                    Sever(part);
                }
            }

            CutOff(BodyPartType.Arm);
            Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(1));
            Assert.That(Worn("gloves"), Is.True, "The tail still holds.");

            CutOff(BodyPartType.Leg);
            Assert.That(Worn("shoes"), Is.True, "The tail still carries it.");

            CutOff(BodyPartType.Tail);
            Assert.That(Worn("gloves"), Is.False);
            Assert.That(Worn("shoes"), Is.False);
        });
    }

    private void Sever(EntityUid part)
    {
        var ev = new AmputateAttemptEvent(part);
        SEntMan.EventBus.RaiseLocalEvent(part, ref ev);
        Assert.That(SEntMan.GetComponent<BodyPartComponent>(part).Body, Is.Null, "The part wasn't cut off.");
    }

    /// <summary>A human is what it was to those who ask by what its parts do: its hands, its legs, its arms and legs.</summary>
    [Test]
    public async Task HumansAnswerByWhatPartsDo()
    {
        await Server.WaitAssertion(() =>
        {
            // The test's player has one hand.
            List<EntityUid> Of(params BodyPartType[] types)
            {
                return types.SelectMany(type => _bodies.GetBodyChildrenOfType(SPlayer, type)).Select(p => p.Id).ToList();
            }

            Assert.Multiple(() =>
            {
                Assert.That(Of(BodyPartType.Hand), Is.Not.Empty);
                Assert.That(_bodies.WgHolders(SPlayer).Select(p => p.Id), Is.EquivalentTo(Of(BodyPartType.Hand)));
                Assert.That(_bodies.WgCarriers(SPlayer).Select(p => p.Id), Is.EquivalentTo(Of(BodyPartType.Leg)));
                Assert.That(_bodies.WgLimbs(SPlayer).Select(p => p.Component.PartType),
                    Is.EquivalentTo(new[] { BodyPartType.Arm, BodyPartType.Arm, BodyPartType.Leg, BodyPartType.Leg }));
                Assert.That(_bodies.WgCarriedWhole(SPlayer), Is.True);
                Assert.That(_bodies.WgLostLimbs(SPlayer), Is.Zero);
            });

            var arm = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).First().Id;
            var leg = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Leg).First().Id;
            Assert.Multiple(() =>
            {
                Assert.That(_bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).Count(p => _bodies.WgHolds(SPlayer, p.Id)), Is.EqualTo(Of(BodyPartType.Hand).Count));
                Assert.That(_bodies.WgCarries(SPlayer, arm), Is.False);
                Assert.That(_bodies.WgCarries(SPlayer, leg), Is.True);
                Assert.That(_bodies.WgHolds(SPlayer, leg), Is.False);
            });

            Sever(arm);
            Sever(leg);
            Assert.Multiple(() =>
            {
                Assert.That(_bodies.WgLostLimbs(SPlayer), Is.EqualTo(2));
                Assert.That(_bodies.WgLimbs(SPlayer), Has.Count.EqualTo(2));
                Assert.That(_bodies.WgHolders(SPlayer).Select(p => p.Id), Is.EquivalentTo(Of(BodyPartType.Hand)));
                Assert.That(_bodies.WgCarriedWhole(SPlayer), Is.False);
            });
        });
    }

    /// <summary>A body that holds with a tail and goes on it answers with the tail, though it is neither a hand nor a leg.</summary>
    [Test]
    public async Task OddBodiesAnswerByWhatPartsDo()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Legless();
            var index = Add(rig, BodyRigKind.Tail, 0);
            rig.Parts[index].Abilities = BodyRigAbility.Holds | BodyRigAbility.Moves;
            Fit(rig);

            var tail = SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer).Shows[index];
            var arm = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).First().Id;
            Assert.Multiple(() =>
            {
                Assert.That(_bodies.WgHolders(SPlayer).Select(p => p.Id), Does.Contain(tail));
                Assert.That(_bodies.WgHolders(SPlayer), Has.Count.EqualTo(3));
                Assert.That(_bodies.WgCarriers(SPlayer).Select(p => p.Id), Is.EquivalentTo(new[] { tail }));
                Assert.That(_bodies.WgLimbs(SPlayer).Select(p => p.Component.PartType),
                    Is.EquivalentTo(new[] { BodyPartType.Arm, BodyPartType.Arm, BodyPartType.Tail }));
                Assert.That(_bodies.WgHolds(SPlayer, tail), Is.True);
                Assert.That(_bodies.WgCarries(SPlayer, tail), Is.True);
                Assert.That(_bodies.WgCarries(SPlayer, arm), Is.False);
                Assert.That(_bodies.WgCarriedWhole(SPlayer), Is.True, "It was made to go on a tail alone.");
                Assert.That(_bodies.WgLostLimbs(SPlayer), Is.Zero, "It never had legs to lose.");
            });

            Sever(tail);
            Assert.Multiple(() =>
            {
                Assert.That(_bodies.WgLostLimbs(SPlayer), Is.EqualTo(1));
                Assert.That(_bodies.WgCarriers(SPlayer), Is.Empty);
                Assert.That(_bodies.WgCarriedWhole(SPlayer), Is.False);
                Assert.That(_bodies.WgHolders(SPlayer), Has.Count.EqualTo(2));
            });
        });
    }

    /// <summary>The layers of what a hand of the player holds, on the client.</summary>
    private List<string> Drawn(string hand)
    {
        return CEntMan.GetComponent<HandsComponent>(CPlayer).WgHeldLayers
            .Where(held => held.Key == hand)
            .SelectMany(held => held.Value)
            .Where(key => !key.EndsWith("-displacement"))
            .ToList();
    }

    private SpriteComponent.Layer Layer(string key)
    {
        var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
        return sprite.LayerMapTryGet(key, out var index) ? (SpriteComponent.Layer) sprite[index] : null;
    }

    /// <summary>A hand in the middle, which items have no art for, draws what it holds as a right hand does.</summary>
    [Test]
    public async Task MiddleHandsDrawItems()
    {
        var rig = _human.Clone();
        var tail = Add(rig, BodyRigKind.Tail, 0);
        rig.Parts[tail].Abilities = BodyRigAbility.Holds;
        Assert.That(rig.Parts[tail].Side, Is.EqualTo(BodyRigSide.Middle));
        var right = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Hand && p.Side == BodyRigSide.Right);

        var client = CEntMan.System<ClientBodyRigSystem>();
        var hash = ServerBodyRigSystem.Hash(rig);
        await Client.WaitPost(() => client.Remember(hash, rig));

        var names = new List<string>();
        await Server.WaitAssertion(() =>
        {
            Fit(rig);
            var limbs = SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer);
            var comp = SEntMan.GetComponent<HandsComponent>(SPlayer);
            foreach (var part in new[] { tail, right })
            {
                var slot = SEntMan.GetComponent<BodyPartComponent>(limbs.Shows[part]).ParentSlot!.Value.Id;
                names.Add(SharedBodySystem.GetPartSlotContainerId(slot));
                Assert.That(comp.Hands.Values.Single(h => h.Name == names[^1]).Location,
                    Is.EqualTo(part == tail ? HandLocation.Middle : HandLocation.Right));
                var item = SEntMan.SpawnAttachedTo("Crowbar", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
                Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(SPlayer, item, comp.Hands[names[^1]], checkActionBlocker: false, animate: false), Is.True);
            }
        });
        await RunTicks(30);
        await Client.WaitAssertion(() =>
        {
            Assert.That(client.IsWorn(CPlayer), Is.True);
            var inTail = Drawn(names[0]);
            var inHand = Drawn(names[1]);
            Assert.That(inTail, Is.Not.Empty, "What the tail holds isn't drawn.");
            Assert.That(inHand, Is.Not.Empty);
            Assert.That(inTail.Intersect(inHand), Is.Empty);
            foreach (var key in inTail.Concat(inHand))
            {
                Assert.That(Layer(key), Is.Not.Null, key);
                Assert.That(Layer(key)!.State.Name, Is.EqualTo("inhand-right"), key);
            }
        });
    }

    /// <summary>Two hands on a side each draw what they hold, at their own anchor, and take off only their own.</summary>
    [Test]
    public async Task HandsOnASideDrawTheirOwn()
    {
        var rig = _human.Clone();
        var arm = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Arm && p.Side == BodyRigSide.Left);
        var hand = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Hand && p.Side == BodyRigSide.Left);
        rig.Parts[hand].Parent = arm;
        var arm2 = Add(rig, BodyRigKind.Arm, 0);
        var hand2 = Add(rig, BodyRigKind.Hand, arm2);
        rig.Parts[arm2].Side = rig.Parts[hand2].Side = BodyRigSide.Left;
        rig.Anchors.RemoveAll(anchor => anchor.Slot == BodyRigAnchorSlot.Hand);
        foreach (var (part, shift) in new[] { (hand, 6), (hand2, 3) })
        {
            var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand, Part = part };
            Array.Fill(anchor.Y, -shift);
            rig.Anchors.Add(anchor);
        }

        var client = CEntMan.System<ClientBodyRigSystem>();
        var hash = ServerBodyRigSystem.Hash(rig);
        await Client.WaitPost(() => client.Remember(hash, rig));

        var names = new List<string>();
        var items = new List<EntityUid>();
        var hands = SEntMan.System<SharedHandsSystem>();
        await Server.WaitAssertion(() =>
        {
            Fit(rig);
            var limbs = SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer);
            var comp = SEntMan.GetComponent<HandsComponent>(SPlayer);
            foreach (var part in new[] { hand, hand2 })
            {
                var slot = SEntMan.GetComponent<BodyPartComponent>(limbs.Shows[part]).ParentSlot!.Value.Id;
                names.Add(SharedBodySystem.GetPartSlotContainerId(slot));
                items.Add(SEntMan.SpawnAttachedTo("Crowbar", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates));
                Assert.That(hands.TryPickup(SPlayer, items[^1], comp.Hands[names[^1]], checkActionBlocker: false, animate: false), Is.True);
            }
        });
        await RunTicks(30);

        var second = new List<string>();
        await Client.WaitAssertion(() =>
        {
            Assert.That(client.IsWorn(CPlayer), Is.True);
            var first = Drawn(names[0]);
            second = Drawn(names[1]);
            Assert.That(first, Is.Not.Empty, "The first hand's item isn't drawn.");
            Assert.That(second, Is.Not.Empty, "The second hand's item isn't drawn.");
            Assert.That(first.Intersect(second), Is.Empty);
            var part = CEntMan.System<SharedBodySystem>().WgPartOf(CPlayer, names[1]);
            Assert.That(part, Is.Not.Null, "The client doesn't know the second hand's part.");
            Assert.That(CEntMan.GetComponent<WGLimbComponent>(part!.Value).Order, Is.EqualTo(hand2));
            foreach (var (keys, shift) in new[] { (first, 6f), (second, 3f) })
            {
                foreach (var key in keys)
                {
                    Assert.That(Layer(key), Is.Not.Null, key);
                    Assert.That(Math.Abs(Layer(key)!.Offset.Y), Is.EqualTo(shift / 32).Within(0.001f), key);
                }
            }
        });

        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<HandsComponent>(SPlayer);
            Assert.That(hands.TryDrop(SPlayer, comp.Hands[names[0]], checkActionBlocker: false), Is.True);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Drawn(names[0]), Is.Empty);
            Assert.That(Drawn(names[1]), Is.EquivalentTo(second));
            Assert.That(second.Select(Layer), Has.None.Null, "Dropping one hand's item took the other's off.");
        });

        // The hand goes before its item does.
        var kept = new List<string>();
        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<HandsComponent>(SPlayer);
            Assert.That(hands.TryPickup(SPlayer, items[0], comp.Hands[names[0]], checkActionBlocker: false, animate: false), Is.True);
        });
        await RunTicks(10);
        await Client.WaitPost(() => kept = Drawn(names[0]));
        Assert.That(kept, Is.Not.Empty);
        await Server.WaitAssertion(() =>
        {
            Sever(SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer).Shows[hand2]);
            Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Hands.Keys.Any(name => name == names[1]), Is.False);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(second.Select(Layer), Has.All.Null, "What the lost hand held is still drawn.");
            Assert.That(Drawn(names[0]), Is.EquivalentTo(kept));
            Assert.That(kept.Select(Layer), Has.None.Null, "The lost hand took the other's item off.");
        });
    }

    /// <summary>A tail or a segment alone hurts no more than an arm or a leg does.</summary>
    [Test]
    public async Task TailsAndSegmentsHurtLikeLimbs()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = _human.Clone();
            Add(rig, BodyRigKind.Tail, 0);
            Add(rig, BodyRigKind.Segment, 0);
            Fit(rig);
            float Cap(BodyPartType type) => SEntMan.GetComponent<PainComponent>(_bodies.GetBodyChildrenOfType(SPlayer, type).First().Id).SoftPainCap.Float();
            Assert.That(Cap(BodyPartType.Tail), Is.EqualTo(Cap(BodyPartType.Arm)));
            Assert.That(Cap(BodyPartType.Segment), Is.EqualTo(Cap(BodyPartType.Leg)));
            Assert.That(Cap(BodyPartType.Segment), Is.LessThan(Cap(BodyPartType.Torso)));
        });
    }

    /// <summary>On low power an arm that hangs from another has power through it, and only its own hand works.</summary>
    [Test]
    public async Task LowPowerReachesAnArmOnAnArm()
    {
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBiotype(WGBiotype.Synthetic);
            var mob = SEntMan.System<StationSpawningSystem>()
                .SpawnPlayerMob(SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates, job: null, profile, station: null);

            // A second left arm, on the first, with a hand of its own.
            var rig = _human.Clone();
            var upper = rig.Parts.FindIndex(p => p is { Kind: BodyRigKind.Arm, Side: BodyRigSide.Left });
            var hand = rig.Parts.First(p => p is { Kind: BodyRigKind.Hand, Side: BodyRigSide.Left }).Clone();
            var lower = rig.Parts[upper].Clone();
            lower.Name = "Second arm";
            lower.Parent = upper;
            rig.Parts.Add(lower);
            hand.Name = "Second hand";
            hand.Parent = rig.Parts.Count - 1;
            rig.Parts.Add(hand);

            Fit(rig, mob);
            var limbs = SEntMan.GetComponent<BodyRigLimbsComponent>(mob);
            var hands = SEntMan.GetComponent<HandsComponent>(mob);
            var (a, b, c) = (limbs.Shows[upper],
                limbs.Shows[rig.Parts.Count - 2],
                limbs.Shows[rig.Parts.FindIndex(p => p is { Kind: BodyRigKind.Arm, Side: BodyRigSide.Right })]);
            var names = hands.Hands.Keys.ToList();
            Assert.That(names, Has.Count.EqualTo(3));
            string HandOn(EntityUid arm) => SharedBodySystem.GetPartSlotContainerId(_bodies.GetBodyChildrenOfType(mob, BodyPartType.Hand)
                .Single(h => _bodies.GetParentPartOrNull(h.Id) == arm).Component.ParentSlot!.Value.Id);
            var (ha, hb, hc) = (HandOn(a), HandOn(b), HandOn(c));

            // The arm of the hand in use is kept, though another is first on its side.
            var system = SEntMan.System<WGLowPowerSystem>();
            SEntMan.System<SharedHandsSystem>().SetActiveHand(mob, hands.Hands[hb]);
            Assert.That(system.SetLowPower(mob, true), Is.True);
            var low = SEntMan.GetComponent<WGLowPowerComponent>(mob);
            Assert.That(low.PoweredArm, Is.EqualTo(b));
            Assert.That(hands.Hands.Keys, Is.EquivalentTo(new[] { hb }));

            void Switch(EntityUid arm, string works)
            {
                low.NextSwitch = default;
                Assert.That(system.TrySwitchArm(mob, arm), Is.True);
                Assert.That(hands.Hands.Keys, Is.EquivalentTo(new[] { works }));
            }

            Switch(c, hc);
            Switch(b, hb);
            Switch(a, ha);
            Switch(b, hb);
            system.SetLowPower(mob, false);
            Assert.That(hands.Hands.Keys, Is.EquivalentTo(names));
            SEntMan.DeleteEntity(mob);
        });
    }
}
