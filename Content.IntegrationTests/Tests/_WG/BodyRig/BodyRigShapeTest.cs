using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.CharacterStudio;
using Content.IntegrationTests.Tests.Interaction;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._DV.Clothing.Events;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Wolfmed.Armor;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Wolfmed.Targeting;
using Content.Shared.Armor;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Doors.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Systems;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>What the shape of a custom body changes: what it is hit in, what its limbs take, what it wears and what that protects.</summary>
[TestOf(typeof(ServerBodyRigSystem))]
public sealed class BodyRigShapeTest : InteractionTest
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

    private void Fit(BodyRigData rig)
    {
        var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
        humanoid.BodyRig = ServerBodyRigSystem.Hash(rig);
        SEntMan.Dirty(SPlayer, humanoid);
        SEntMan.System<ServerBodyRigSystem>().FitLimbs(SPlayer, humanoid.BodyRig, rig);
    }

    /// <summary>The human with another part, drawn as a block over all of its frame or over nothing new.</summary>
    private static BodyRigPart Add(BodyRigData rig, BodyRigKind kind, bool large)
    {
        var part = new BodyRigPart { Name = $"{kind} {rig.Parts.Count}", Kind = kind, Parent = 0 };
        part.Pixels = (byte[]) rig.Parts[0].Pixels.Clone();
        if (large)
            Array.Fill(part.Pixels, (byte) 255);

        rig.Parts.Add(part);
        return part;
    }

    private BodyRigData Headless()
    {
        var rig = _human.Clone();
        StudioBody.Remove(rig, rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Head));
        return rig;
    }

    private EntityUid Only(BodyPartType type) => _bodies.GetBodyChildrenOfType(SPlayer, type).Single().Id;

    private float Radius(string fixture)
    {
        return SEntMan.GetComponent<FixturesComponent>(SPlayer).Fixtures.TryGetValue(fixture, out var found) ? found.Shape.Radius : 0f;
    }

    /// <summary>A large body is hit in a large circle but moves in its species', a small one is small, and neither stays so.</summary>
    [Test]
    public async Task HitShapeFollowsTheArt()
    {
        await Server.WaitAssertion(() =>
        {
            var physics = SEntMan.GetComponent<PhysicsComponent>(SPlayer);
            var mass = physics.FixturesMass;
            var radius = Radius(BodyRigShapeSystem.BodyFixture);

            Fit(_human);
            Assert.Multiple(() =>
            {
                Assert.That(Radius(BodyRigShapeSystem.BodyFixture), Is.EqualTo(radius).Within(0.001f));
                Assert.That(Radius(BodyRigShapeSystem.HitFixture), Is.Zero);
                Assert.That(physics.FixturesMass, Is.EqualTo(mass).Within(mass * 0.01f));
            });

            var large = _human.Clone();
            Add(large, BodyRigKind.None, true);
            Fit(large);
            Fit(large);
            var hit = SEntMan.GetComponent<FixturesComponent>(SPlayer).Fixtures[BodyRigShapeSystem.HitFixture];
            Assert.Multiple(() =>
            {
                Assert.That(Radius(BodyRigShapeSystem.BodyFixture), Is.EqualTo(radius).Within(0.001f), "It must fit through doors.");
                Assert.That(hit.Shape.Radius, Is.EqualTo(0.65f).Within(0.001f));
                Assert.That(hit.CollisionLayer & (int) CollisionGroup.BulletImpassable, Is.Not.Zero);
                Assert.That(hit.CollisionMask, Is.Zero, "It must block nothing.");
                Assert.That(physics.FixturesMass, Is.EqualTo(mass * 2).Within(mass * 0.01f));
            });

            var small = _human.Clone();
            small.Parts.RemoveAll(p => p.Kind != BodyRigKind.Torso);
            Fit(small);
            Assert.Multiple(() =>
            {
                Assert.That(Radius(BodyRigShapeSystem.BodyFixture), Is.EqualTo(radius * 0.75f).Within(0.001f));
                Assert.That(Radius(BodyRigShapeSystem.HitFixture), Is.Zero);
                Assert.That(physics.FixturesMass, Is.EqualTo(mass / 2).Within(mass * 0.01f));
            });

            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer, HumanoidCharacterProfile.DefaultWithSpecies("Human"));
            Assert.Multiple(() =>
            {
                Assert.That(Radius(BodyRigShapeSystem.BodyFixture), Is.EqualTo(radius).Within(0.001f));
                Assert.That(physics.FixturesMass, Is.EqualTo(mass).Within(mass * 0.01f));
                Assert.That(SEntMan.HasComponent<BodyRigShapeComponent>(SPlayer), Is.False);
            });
        });
    }

    /// <summary>The circle a large body is hit in doesn't stop it at a wall its own doesn't touch, whatever mask it was given.</summary>
    [Test]
    public async Task HitShapeBlocksNothing()
    {
        await Server.WaitAssertion(() =>
        {
            var large = _human.Clone();
            Add(large, BodyRigKind.None, true);
            Fit(large);
            var wall = SEntMan.SpawnAttachedTo("WallSolid", SEntMan.GetCoordinates(TargetCoords));
            var fixtures = SEntMan.GetComponent<FixturesComponent>(SPlayer);
            var hit = fixtures.Fixtures[BodyRigShapeSystem.HitFixture];
            SEntMan.System<SharedPhysicsSystem>().SetCollisionMask(SPlayer, BodyRigShapeSystem.HitFixture, hit, (int) CollisionGroup.MobMask, fixtures);

            bool Collides(Fixture own)
            {
                var ev = new Robust.Shared.Physics.Events.PreventCollideEvent(SPlayer,
                    wall,
                    SEntMan.GetComponent<PhysicsComponent>(SPlayer),
                    SEntMan.GetComponent<PhysicsComponent>(wall),
                    own,
                    SEntMan.GetComponent<FixturesComponent>(wall).Fixtures.Values.First());
                SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref ev);
                return !ev.Cancelled;
            }

            Assert.That(Collides(hit), Is.False);
            Assert.That(Collides(fixtures.Fixtures[BodyRigShapeSystem.BodyFixture]), Is.True);
            SEntMan.DeleteEntity(wall);
        });
    }

    /// <summary>
    /// A large limb takes more than a small one, but a body's arms, hands, legs and feet together no more than a human's.
    /// Tails and segments come on top, and don't thin out the rest.
    /// </summary>
    [Test]
    public async Task LimbsShareAHumansToughness()
    {
        await Server.WaitAssertion(() =>
        {
            float Takes(EntityUid limb) => SEntMan.GetComponent<WolfmedBodyPartComponent>(limb).MaxDamage.Float();
            Dictionary<EntityUid, float> Limbs() => _bodies.GetBodyChildren(SPlayer)
                .Where(part => part.Component.PartType is not (BodyPartType.Torso or BodyPartType.Head))
                .ToDictionary(part => part.Id, part => Takes(part.Id));

            float Stock(EntityUid limb)
            {
                SEntMan.GetComponent<MetaDataComponent>(limb).EntityPrototype!.TryComp(out WolfmedBodyPartComponent stock, SEntMan.ComponentFactory);
                return stock!.MaxDamage.Float();
            }

            Fit(_human);
            Assert.That(Limbs().All(limb => limb.Value.Equals(Stock(limb.Key))), Is.True, "A body like a human's isn't like a human's.");
            var human = Limbs().Values.Sum();
            var torso = Takes(Only(BodyPartType.Torso));

            var rig = _human.Clone();
            foreach (var kind in new[] { BodyRigKind.Segment, BodyRigKind.Segment, BodyRigKind.Tail, BodyRigKind.Tail })
            {
                Add(rig, kind, true);
            }

            Fit(rig);
            var armId = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).First().Id;
            var arm = SEntMan.GetComponent<WolfmedBodyPartComponent>(armId);
            SEntMan.GetComponent<MetaDataComponent>(armId).EntityPrototype!.TryComp(out WolfmedBodyPartComponent stockArm, SEntMan.ComponentFactory);
            var arms = _bodies.GetBodyChildren(SPlayer)
                .Where(part => part.Component.PartType is not (BodyPartType.Torso or BodyPartType.Head or BodyPartType.Tail or BodyPartType.Segment))
                .Sum(part => Takes(part.Id));
            // The spare parts make the body larger, and CharacterSize makes every limb of a larger body tougher.
            var size = SEntMan.System<BodyRigShapeSystem>().Toughness(SPlayer);
            Assert.Multiple(() =>
            {
                Assert.That(Limbs(), Has.Count.EqualTo(12));
                Assert.That(arms, Is.EqualTo(human * size).Within(2f), "Tails and segments thin out the arms and legs.");
                Assert.That(Limbs().Values.Sum(), Is.GreaterThan(arms), "Tails and segments take nothing of their own.");
                Assert.That(Takes(Only(BodyPartType.Torso)), Is.EqualTo(torso));
                Assert.That(arm.AmputationThresholds["Slash"].Float(),
                    Is.EqualTo(stockArm!.AmputationThresholds["Slash"].Float() * size).Within(0.1f));
            });

            // Spare legs thin out the arms and legs, and leave what comes on top of them alone.
            rig = _human.Clone();
            foreach (var kind in new[] { BodyRigKind.Leg, BodyRigKind.Leg, BodyRigKind.Tail, BodyRigKind.Segment })
            {
                Add(rig, kind, true);
            }

            Fit(rig);
            size = SEntMan.System<BodyRigShapeSystem>().Toughness(SPlayer);
            armId = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).First().Id;
            Assert.That(Takes(armId), Is.LessThan(Stock(armId) * size), "Spare legs are free.");
            foreach (var type in new[] { BodyPartType.Tail, BodyPartType.Segment })
            {
                var extra = Only(type);
                Assert.That(Takes(extra), Is.EqualTo(Stock(extra) * 1.5f * size).Within(0.5f), $"Spare legs thin out the {type}.");
            }

            rig = _human.Clone();
            var hands = rig.Parts.FindAll(p => p.Kind == BodyRigKind.Arm);
            Array.Fill(hands[0].Pixels, (byte) 255);
            Array.Clear(hands[1].Pixels);
            hands[1].Pixels[3] = 255;
            Fit(rig);
            var sides = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).ToDictionary(part => part.Component.Symmetry, part => Takes(part.Id));
            // The large arm takes half as much again; the one-pixel arm still takes as much as a human's would here.
            Assert.That(sides[BodyPartSymmetry.Right], Is.EqualTo(sides[BodyPartSymmetry.Left] * 1.5f).Within(0.5f));
        });
    }

    /// <summary>A body drawn without a head has none to lose or put a hat on; the one it thinks with is hit in its torso.</summary>
    [Test]
    public async Task HeadlessIsALook()
    {
        await Server.WaitAssertion(() =>
        {
            var targets = SEntMan.System<WoundTargetResolver>();
            var routing = SEntMan.System<WoundDamageRoutingSystem>();
            var detach = SEntMan.System<WolfmedBodySystem>();
            var inventory = SEntMan.System<InventorySystem>();
            var head = Only(BodyPartType.Head);
            var torso = Only(BodyPartType.Torso);
            var coords = SEntMan.GetCoordinates(TargetCoords);
            EntityUid Item(string id) => SEntMan.SpawnAttachedTo(id, coords);
            bool Wears(string id, string slot) => inventory.CanEquip(SPlayer, Item(id), slot, out _);

            Fit(_human);
            Assert.That(targets.TryResolveAvailable(SPlayer, TargetBodyPart.Head, out var part) ? part : default, Is.EqualTo(head));
            Assert.That(detach.MayDetach(head), Is.True);
            Assert.That(Wears("ClothingHeadHatTophat", "head"), Is.True);

            Fit(Headless());
            Assert.Multiple(() =>
            {
                Assert.That(Only(BodyPartType.Head), Is.EqualTo(head));
                foreach (var zone in new[] { TargetBodyPart.Head, TargetBodyPart.Torso })
                {
                    var hits = Enumerable.Range(0, 2000).Select(_ => targets.TryResolveAvailable(SPlayer, zone, out part) ? part : default).ToList();
                    Assert.That(hits, Is.All.EqualTo(torso).Or.EqualTo(head));
                    Assert.That(hits.Count(hit => hit == head) / 2000f, Is.EqualTo(WoundTargetResolver.HiddenHeadShare).Within(0.06f), $"{zone}");
                }

                Assert.That(targets.GetMatchingParts(SPlayer, TargetBodyPart.Head), Is.EqualTo(new[] { head }));
                Assert.That(targets.Aimed(SPlayer, TargetBodyPart.Head, 0, out _), Is.EqualTo(new[] { torso }));
                Assert.That(Enumerable.Range(0, 1000).Select(_ => routing.ResolveDamagePart(SPlayer, null)), Has.Some.EqualTo(head));
                Assert.That(detach.MayDetach(head), Is.False);
                Assert.That(detach.TryDetachPart(head), Is.False);
                Assert.That(Wears("ClothingHeadHatTophat", "head"), Is.False);
                Assert.That(Wears("ClothingMaskBreath", "mask"), Is.True, "It still breathes.");
                Assert.That(Wears("ClothingHeadsetGrey", "ears"), Is.True, "It still hears.");
            });

            // Dressed without being asked, as a job does.
            var bag = Item("ClothingBackpack");
            var hat = Item("ClothingHeadHatTophat");
            Assert.That(inventory.TryEquip(SPlayer, bag, "back", force: true), Is.True);
            Assert.That(inventory.TryEquip(SPlayer, hat, "head", force: true), Is.True);
            var gear = new StartingGearEquippedEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref gear);
            Assert.That(inventory.TryGetSlotEntity(SPlayer, "head", out _), Is.False);
            Assert.That(SEntMan.GetComponent<TransformComponent>(hat).ParentUid, Is.EqualTo(bag));

            Fit(_human);
            Assert.That(Wears("ClothingHeadHatTophat", "head"), Is.True);
        });
    }

    /// <summary>Without a head a suit alone holds the pressure, as soon as the body is worn and until it is taken off.</summary>
    [Test]
    public async Task HeadlessNeedsNoHelmet()
    {
        await Server.WaitAssertion(() =>
        {
            var barotrauma = SEntMan.EnsureComponent<BarotraumaComponent>(SPlayer);
            barotrauma.ProtectionSlots = new List<string> { "head", "outerClothing" };
            var suit = SEntMan.SpawnAttachedTo("ClothingOuterHardsuitEngineering", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, suit, "outerClothing", force: true), Is.True);
            Assert.That(barotrauma.LowPressureMultiplier, Is.EqualTo(1f));
            var headless = Headless();
            headless.Measurements = Content.Shared._WG.CharacterSize.BodyMeasurements.Standard;
            Fit(headless);
            Assert.That(barotrauma.LowPressureMultiplier, Is.Not.EqualTo(1f));
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer, HumanoidCharacterProfile.DefaultWithSpecies("Human"));
            Assert.That(barotrauma.LowPressureMultiplier, Is.EqualTo(1f));
        });
    }

    /// <summary>A vest protects what is drawn in it: not a segment, unless that wears the vest, and what covers legs wraps it.</summary>
    [Test]
    public async Task ArmorProtectsWhatIsDrawnInIt()
    {
        await Server.WaitAssertion(() =>
        {
            var armor = SEntMan.System<WolfmedPartArmorSystem>();
            var inventory = SEntMan.System<InventorySystem>();
            var suit = SEntMan.SpawnAttachedTo("ClothingOuterArmorBasic", SEntMan.GetCoordinates(TargetCoords));
            var comp = SEntMan.GetComponent<ArmorComponent>(suit);
            Assert.That(inventory.TryEquip(SPlayer, suit, "outerClothing", force: true), Is.True);

            bool Protects(BodyRigWear wear)
            {
                var rig = _human.Clone();
                Add(rig, BodyRigKind.Segment, false).WearAll(wear);
                Fit(rig);
                var segment = Only(BodyPartType.Segment);
                return armor.Protects((suit, comp), segment, SEntMan.GetComponent<BodyPartComponent>(segment));
            }

            comp.Coverage = new HashSet<BodyPartType> { BodyPartType.Torso };
            Assert.Multiple(() =>
            {
                Assert.That(Protects(BodyRigWear.None), Is.False);
                Assert.That(Protects(BodyRigWear.Wrap), Is.False);
                Assert.That(Protects(BodyRigWear.Torso), Is.True);
                Assert.That(Protects(BodyRigWear.Under), Is.True);
            });

            comp.Coverage.Add(BodyPartType.Leg);
            Assert.That(Protects(BodyRigWear.Wrap), Is.True);
            Assert.That(Protects(BodyRigWear.None), Is.False);

            var torso = Only(BodyPartType.Torso);
            Assert.That(armor.Protects((suit, comp), torso, SEntMan.GetComponent<BodyPartComponent>(torso)), Is.True);

            // What goes by its own type is protected by none of it when it is bare.
            var bare = _human.Clone();
            bare.Parts[bare.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso)].WearAll(BodyRigWear.None);
            Fit(bare);
            Assert.That(armor.Protects((suit, comp), torso, SEntMan.GetComponent<BodyPartComponent>(torso)), Is.False);

            // On a body of no such make it is armoured as any limb there.
            comp.Coverage = new HashSet<BodyPartType> { BodyPartType.Arm };
            var unarmed = _human.Clone();
            unarmed.Parts[unarmed.Parts.FindIndex(p => p.Kind == BodyRigKind.Arm && p.Side == BodyRigSide.Left)].WearAll(BodyRigWear.None);
            Fit(unarmed);
            var other = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetCoordinates(TargetCoords));
            var arm = Arm(SPlayer);
            var armPart = SEntMan.GetComponent<BodyPartComponent>(arm);
            var theirs = Arm(other);
            var (parent, armSlot) = _bodies.GetParentPartAndSlotOrNull(theirs)!.Value;
            var (own, ownSlot) = _bodies.GetParentPartAndSlotOrNull(arm)!.Value;
            Assert.That(armor.Protects((suit, comp), arm, armPart), Is.False);
            Assert.That(_bodies.DetachPart(parent, armSlot, theirs), Is.True);
            Assert.That(_bodies.DetachPart(own, ownSlot, arm), Is.True);
            Assert.That(_bodies.AttachPart(parent, armSlot, arm), Is.True);
            Assert.That(armor.Protects((suit, comp), arm, armPart), Is.True);
            comp.Coverage = new HashSet<BodyPartType> { BodyPartType.Torso, BodyPartType.Leg };

            EntityUid Arm(EntityUid body) => _bodies.GetBodyChildrenOfType(body, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).Single().Id;

            // A head that isn't drawn is in the torso.
            var head = Only(BodyPartType.Head);
            var part = SEntMan.GetComponent<BodyPartComponent>(head);
            Fit(_human);
            Assert.That(armor.Protects((suit, comp), head, part), Is.False);
            Fit(Headless());
            Assert.That(armor.Protects((suit, comp), head, part), Is.True);
            comp.Coverage = new HashSet<BodyPartType> { BodyPartType.Head };
            Assert.That(armor.Protects((suit, comp), head, part), Is.False);

            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer, HumanoidCharacterProfile.DefaultWithSpecies("Human"));
            Assert.That(armor.Protects((suit, comp), Only(BodyPartType.Head), part), Is.True);
            Assert.That(_bodies.GetBodyChildren(SPlayer).Where(p => SEntMan.HasComponent<BodyRigWearsComponent>(p.Id)), Is.Empty);
        });
    }

    /// <summary>A large body is where it moves: what is beside it isn't in its way, and it reaches and is reached as any.</summary>
    [Test]
    public async Task LargeBodiesAreWhereTheyMove()
    {
        await Server.WaitAssertion(() =>
        {
            var shape = SEntMan.System<BodyRigShapeSystem>();
            var transform = SEntMan.System<SharedTransformSystem>();
            var interaction = SEntMan.System<SharedInteractionSystem>();
            var doors = SEntMan.System<SharedDoorSystem>();
            var door = SEntMan.SpawnAttachedTo(Airlock, SEntMan.GetCoordinates(TargetCoords));
            var grid = SEntMan.GetComponent<TransformComponent>(door).GridUid!.Value;
            var at = transform.GetWorldPosition(SPlayer);

            void Move(float x) => transform.SetWorldPosition(SPlayer, at + new Vector2(x, 0f));

            float Reach(bool own)
            {
                var item = SEntMan.Spawn("MobHuman", transform.GetMapCoordinates(SPlayer));
                var found = 0f;
                for (var x = 1f; x < 4f; x += 0.05f)
                {
                    transform.SetWorldPosition(item, transform.GetWorldPosition(SPlayer) + new Vector2(0f, x));
                    if (own
                            ? interaction.InRangeUnobstructed(SPlayer, item, collisionMask: CollisionGroup.None)
                            : interaction.InRangeUnobstructed(item, SPlayer, collisionMask: CollisionGroup.None))
                        found = x;
                }

                SEntMan.DeleteEntity(item);
                return found;
            }

            Fit(_human);
            var reach = Reach(true);
            Assert.That(reach, Is.GreaterThan(1.5f));
            Assert.That(Reach(false), Is.EqualTo(reach).Within(0.001f));

            var large = _human.Clone();
            Add(large, BodyRigKind.None, true);
            Fit(large);
            var bounds = SEntMan.System<EntityLookupSystem>().GetWorldAABB(SPlayer);
            var physics = SEntMan.GetComponent<PhysicsComponent>(door);
            Assert.Multiple(() =>
            {
                Assert.That(bounds.Width, Is.GreaterThan(1.2f), "It isn't hit in a larger circle.");
                Assert.That(shape.Bounds(SPlayer, bounds).Width, Is.LessThan(0.8f));
                Assert.That(Reach(true), Is.EqualTo(reach).Within(0.06f));
                Assert.That(Reach(false), Is.EqualTo(reach).Within(0.06f));
            });

            var tile = SEntMan.System<SharedMapSystem>().TileIndicesFor(grid, SEntMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(grid), SEntMan.GetCoordinates(TargetCoords));
            Assert.Multiple(() =>
            {
                Assert.That(shape.IsOnTile(SPlayer, grid, tile), Is.False);
                Assert.That(doors.GetColliding(door, physics), Does.Not.Contain(SPlayer), "The door can't close on it.");
                Assert.That(shape.IsNear(SPlayer, at + new Vector2(0.5f, 0f), 0.1f), Is.False);
            });

            Move(0.9f);
            Assert.Multiple(() =>
            {
                Assert.That(shape.IsOnTile(SPlayer, grid, tile), Is.True);
                Assert.That(doors.GetColliding(door, physics), Does.Contain(SPlayer));
            });

            Move(0f);
            SEntMan.DeleteEntity(door);
        });
    }

    /// <summary>A small body burns as much oxygen as any, so its breaths from a tank are no smaller.</summary>
    [Test]
    public async Task BreathsAreLargeEnough()
    {
        await Server.WaitAssertion(() =>
        {
            var at = SEntMan.GetCoordinates(PlayerCoords);
            var mask = SEntMan.SpawnAttachedTo("ClothingMaskBreath", at);
            var tank = SEntMan.SpawnAttachedTo("OxygenTankFilled", at);
            var internals = SEntMan.EnsureComponent<InternalsComponent>(SPlayer);
            SEntMan.System<SharedInternalsSystem>().ConnectBreathTool((SPlayer, internals), mask);
            internals.GasTankEntity = tank;

            float Breath()
            {
                var ev = new InhaleLocationEvent();
                SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref ev);
                return ev.Gas?.Volume ?? 0f;
            }

            Fit(_human);
            var breath = Breath();
            Assert.That(breath, Is.Positive);

            var small = _human.Clone();
            small.Parts.RemoveAll(p => p.Kind != BodyRigKind.Torso);
            Fit(small);
            Assert.That(Breath(), Is.EqualTo(breath).Within(0.001f));

            var large = _human.Clone();
            Add(large, BodyRigKind.None, true);
            Fit(large);
            Assert.That(Breath(), Is.EqualTo(breath * 1.12f).Within(0.001f));
            internals.BreathTools.Clear();
            internals.GasTankEntity = null;
        });
    }

    /// <summary>A large body needs more and is hard to shove; a small one needs less, and what it wears and holds slows it more.</summary>
    [Test]
    public async Task SizeIsPaidFor()
    {
        await Server.WaitAssertion(() =>
        {
            var shape = SEntMan.System<BodyRigShapeSystem>();
            var hunger = SEntMan.EnsureComponent<HungerComponent>(SPlayer);
            SEntMan.System<HungerSystem>().SetHunger(SPlayer, hunger.Thresholds[HungerThreshold.Okay], hunger);
            var rate = hunger.ActualDecayRate;
            Assert.That(rate, Is.Positive);

            (float Walk, float Run) Worn()
            {
                var ev = new ModifyClothingSlowdownEvent(0.8f, 1.1f);
                SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref ev);
                return (ev.WalkModifier, ev.RunModifier);
            }

            var other = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetCoordinates(TargetCoords));
            Fit(_human);
            Assert.Multiple(() =>
            {
                Assert.That(hunger.ActualDecayRate, Is.EqualTo(rate).Within(0.0001f));
                Assert.That(Worn(), Is.EqualTo((0.8f, 1.1f)));
                Assert.That(shape.ShoveResistance(other, SPlayer), Is.Zero);
                Assert.That(shape.Needs(null), Is.EqualTo(1f));
            });

            var large = _human.Clone();
            Add(large, BodyRigKind.None, true);
            Fit(large);
            Assert.Multiple(() =>
            {
                Assert.That(shape.Needs(SPlayer), Is.EqualTo(1.12f).Within(0.0001f));
                Assert.That(shape.Appetite(SPlayer), Is.EqualTo(1.3f).Within(0.0001f));
                Assert.That(hunger.ActualDecayRate, Is.EqualTo(rate * 1.3f).Within(0.0001f));
                Assert.That(Worn().Walk, Is.EqualTo(0.836f).Within(0.001f));
                Assert.That(Worn().Run, Is.EqualTo(1.1f), "Load relief only applies to penalties.");
                Assert.That(shape.Burden(SPlayer, 0f, 1f), Is.EqualTo((0f, 1f)));
                Assert.That(shape.ShoveResistance(other, SPlayer), Is.EqualTo(0.15f).Within(0.001f));
                Assert.That(shape.ShoveResistance(SPlayer, other), Is.EqualTo(-0.15f).Within(0.001f));
            });

            var small = _human.Clone();
            small.Parts.RemoveAll(p => p.Kind != BodyRigKind.Torso);
            Fit(small);
            // A torso alone is 480 of a human's 1046 pixels, smaller than the sliders go.
            var shrunk = shape.Metrics(SPlayer);
            Assert.Multiple(() =>
            {
                Assert.That(shrunk.Shrink, Is.InRange(1.8f, 1.9f));
                Assert.That(hunger.ActualDecayRate, Is.EqualTo(rate * shrunk.Appetite).Within(0.0001f));
                Assert.That(shrunk.Appetite, Is.EqualTo(0.767f).Within(0.001f));
                Assert.That(Worn().Walk, Is.EqualTo(0.763f).Within(0.001f));
                Assert.That(Worn().Run, Is.EqualTo(1.1f), "It is slowed more, and sped up as much.");
            });

            Server.CfgMan.SetCVar(BodyRigCVars.ShapeStats, false);
            Fit(large);
            Server.CfgMan.SetCVar(BodyRigCVars.ShapeStats, true);
            Assert.That(shape.Needs(SPlayer), Is.EqualTo(1f));
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer, HumanoidCharacterProfile.DefaultWithSpecies("Human"));
            Assert.That(hunger.ActualDecayRate, Is.EqualTo(rate).Within(0.0001f));
        });
    }
}
