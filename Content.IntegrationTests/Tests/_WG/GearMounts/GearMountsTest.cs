using System.Linq;
using System.Numerics;
using Content.Client.Inventory;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Administration.Systems;
using Content.Server.Polymorph.Systems;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.GearMounts;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Cloning;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.GearMounts;

/// <summary>A body with a tail that carries a pack has a slot for one, which takes only what fits and goes with the tail.</summary>
[TestOf(typeof(WGGearMountSystem))]
public sealed class GearMountsTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private const string Pack = "WGGearMountPack";
    private const string Saddlebags = "WGClothingMountSaddlebags";

    private BodyRigData _rig = default!;
    private InventorySystem _inventory = default!;
    private string _slot = default!;
    private EntityUid _tail;

    public override async Task Setup()
    {
        await base.Setup();
        _inventory = SEntMan.System<InventorySystem>();
        var client = CEntMan.System<ClientBodyRigSystem>();
        await Client.WaitPost(() => _rig = client.Template("Human", Sex.Male)!);
        Assert.That(_rig, Is.Not.Null, "The client couldn't read the human art.");
        _rig = _rig.Clone();

        // Behind the body from the front and over it from the back, and in it from the sides.
        _rig.Parts.Add(new BodyRigPart
        {
            Name = "[b]tail",
            Kind = BodyRigKind.Tail,
            Parent = 0,
            Mount = Pack,
            Pixels = (byte[]) _rig.Parts[4].Pixels.Clone(),
            Depth = new[] { BodyRigDepth.Behind, BodyRigDepth.Front, BodyRigDepth.Body, BodyRigDepth.Body },
        });
        var part = _rig.Parts.Count - 1;
        _slot = WGGearMount.SlotName(part, Pack);
        _rig.Anchors.Add(new BodyRigAnchor
        {
            Slot = BodyRigAnchorSlot.Mount,
            Part = part,
            X = new[] { 1, 2, 3, 4 },
            Y = new[] { 8, 8, 8, 8 },
        });
        Assert.That(BodyRigRules.Validate(_rig.Clone(), BodyRigRules.Limits.Default), Is.Null);

        var hash = ServerBodyRigSystem.Hash(_rig);
        await Client.WaitPost(() => client.Remember(hash, _rig));
        await Server.WaitAssertion(() =>
        {
            Wear(hash);
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(SPlayer, hash, _rig);
            _tail = SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(SPlayer, BodyPartType.Tail).Single().Id;
        });
        await RunTicks(10);
    }

    private void Wear(string hash)
    {
        var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
        humanoid.BodyRig = hash;
        SEntMan.Dirty(SPlayer, humanoid);
    }

    private EntityUid Spawn(string prototype)
    {
        return SEntMan.SpawnAttachedTo(prototype, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
    }

    private async Task<EntityUid> Equip()
    {
        EntityUid bags = default;
        await Server.WaitAssertion(() =>
        {
            bags = Spawn(Saddlebags);
            Assert.That(_inventory.TryEquip(SPlayer, bags, _slot), Is.True);
        });
        await RunTicks(10);
        return bags;
    }

    /// <summary>
    /// A copy of a body, polymorphed or cloned, has its limbs, mounts and poses too. A polymorph has them in time for
    /// what the body carries, and gives it back.
    /// </summary>
    [Test]
    public async Task CopiesAreFitted([Values] bool clone)
    {
        var bodies = SEntMan.System<SharedBodySystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        EntityUid mob = default;
        EntityUid copy = default;
        EntityUid bags = default;
        EntityUid held = default;
        await Server.WaitAssertion(() =>
        {
            // A third hand, which only the custom body has, and a pose.
            var rig = _rig.Clone();
            var hand = rig.Parts[rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Hand)].Clone();
            rig.Parts.Add(hand);
            rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Nod", Frames = { new BodyRigFrame() } });
            Assert.That(BodyRigRules.Validate(rig.Clone(), BodyRigRules.Limits.Default), Is.Null);
            var hash = ServerBodyRigSystem.Hash(rig);

            mob = Spawn("MobHuman");
            SEntMan.GetComponent<HumanoidAppearanceComponent>(mob).BodyRig = hash;
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(mob, hash, rig);
            bags = Spawn(Saddlebags);
            Assert.That(_inventory.TryEquip(mob, bags, _slot, true, true), Is.True);
            for (var i = 0; i < 3; i++)
            {
                held = Spawn("Crowbar");
                Assert.That(hands.TryPickupAnyHand(mob, held, checkActionBlocker: false), Is.True);
            }

            if (clone)
            {
                // In the order of CloningSystem.
                copy = Spawn("MobHuman");
                SEntMan.System<SharedHumanoidAppearanceSystem>().CloneAppearance(mob, copy);
                var ev = new CloningEvent(mob, copy);
                SEntMan.EventBus.RaiseLocalEvent(mob, ref ev);
            }
            else
            {
                copy = SEntMan.System<PolymorphSystem>().PolymorphEntity(mob, "TestHumanMorph")!.Value;
            }
        });
        await RunTicks(10);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(bodies.GetBodyChildrenOfType(copy, BodyPartType.Tail).Count(), Is.EqualTo(1));
                Assert.That(SEntMan.GetComponent<HandsComponent>(copy).Count, Is.EqualTo(3));
                Assert.That(SEntMan.GetComponent<InventoryComponent>(copy).Slots.Any(s => s.Name == _slot), Is.True);
                Assert.That(SEntMan.GetComponent<BodyRigPosesComponent>(copy).Poses, Has.Count.EqualTo(1));
                Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(copy).BodyRigPresent, Is.EqualTo(ulong.MaxValue));
            });

            if (!clone)
            {
                Carries(copy);
                SEntMan.System<PolymorphSystem>().Revert(copy);
                Carries(mob);
            }
        });

        void Carries(EntityUid body)
        {
            Assert.That(_inventory.TryGetSlotEntity(body, _slot, out var worn) && worn == bags, Is.True, "It wears its gear.");
            Assert.That(hands.EnumerateHeld(body).Count(), Is.EqualTo(3), "It holds what it held.");
        }
    }

    private SlotDefinition[] Slots(bool server)
    {
        return server
            ? SEntMan.GetComponent<InventoryComponent>(SPlayer).Slots
            : CEntMan.GetComponent<InventoryComponent>(CPlayer).Slots;
    }

    [Test]
    public async Task SlotTakesWhatFits()
    {
        await Server.WaitAssertion(() =>
        {
            var backpack = Spawn("ClothingBackpack");
            var band = Spawn("WGClothingMountBand");
            var slot = Slots(true).Single(s => s.Name == _slot);
            Assert.Multiple(() =>
            {
                Assert.That(slot.DisplayName, Does.Contain("btail"), "A name can't carry markup.");
                Assert.That(_inventory.CanEquip(SPlayer, backpack, _slot, out _), Is.False);
                Assert.That(_inventory.CanEquip(SPlayer, band, _slot, out _), Is.False, "Mount gear goes on its own mounts only.");
                Assert.That(_inventory.TryEquip(SPlayer, backpack, _slot, true, true), Is.False, "Nor by force.");
                Assert.That(_inventory.TryEquip(SPlayer, band, _slot, true, true), Is.False);
                Assert.That(_inventory.CanEquip(SPlayer, Spawn(Saddlebags), "back", out _), Is.False);
            });
        });

        Assert.That(Slots(false).Any(s => s.Name == _slot), Is.True);
        var bags = await Equip();
        await Client.WaitAssertion(() =>
        {
            var inventory = CEntMan.System<InventorySystem>();
            Assert.Multiple(() =>
            {
                Assert.That(inventory.TryGetSlotEntity(CPlayer, _slot, out var worn), Is.True);
                Assert.That(worn, Is.EqualTo(CEntMan.GetEntity(SEntMan.GetNetEntity(bags))));
                var data = CEntMan.GetComponent<InventorySlotsComponent>(CPlayer).SlotData;
                Assert.That(data.TryGetValue(_slot, out var slot) && slot.HeldEntity == worn, Is.True, "The player's slot button shows it.");
                var cells = Slots(false).Where(s => s.SlotGroup == "Default").Select(s => s.UIWindowPosition).ToList();
                Assert.That(cells, Is.Unique, "No two slots share a place in the window.");
                Assert.That(cells, Has.No.Member(InventorySystem.WgToggleCell), "The button that closes the window stays clear.");
            });
        });

        // The client reads its slots again from the template with every state.
        await Server.WaitPost(() => SEntMan.Dirty(SPlayer, SEntMan.GetComponent<InventoryComponent>(SPlayer)));
        await RunTicks(10);
        Assert.That(Slots(false).Any(s => s.Name == _slot), Is.True);
        Assert.That(Slots(false), Has.Length.EqualTo(Slots(true).Length));
    }

    /// <summary>Only the copy at the depth the part has in the facing shown is seen, at the part's anchor.</summary>
    [Test]
    public async Task GearIsDrawnAtItsPart()
    {
        await Equip();
        await Check();

        // Drawing the same body again leaves it where it was.
        await Client.WaitPost(() => CEntMan.System<ClientBodyRigSystem>().Refresh(CPlayer));
        await Check();

        async Task Check()
        {
            for (var f = 0; f < 4; f++)
            {
                var facing = f;
                await Client.WaitPost(() => CEntMan.System<ClientBodyRigSystem>().SetFacing(CPlayer,
                    new[] { Direction.South, Direction.North, Direction.East, Direction.West }[facing]));
                await RunTicks(3);
                await Client.WaitAssertion(() =>
                {
                    var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
                    var sprites = CEntMan.System<SpriteSystem>();
                    var keys = CEntMan.GetComponent<InventorySlotsComponent>(CPlayer).VisualLayerKeys[_slot];
                    Assert.That(keys, Has.Count.EqualTo(3));
                    int Index(string key)
                    {
                        Assert.That(sprites.LayerMapTryGet((CPlayer, sprite), key, out var index, false), Is.True, key);
                        return index;
                    }

                    var shown = keys.Where(k => sprite[Index(k)].Visible).ToList();
                    Assert.That(shown, Has.Count.EqualTo(1), $"facing {facing}");
                    var at = Index(shown[0]);
                    var body = Index(ClientBodyRigSystem.BodyKey);
                    var front = Index(ClientBodyRigSystem.FrontKey);
                    Assert.Multiple(() =>
                    {
                        Assert.That(at > front, Is.EqualTo(facing == 1), "Over the front from the back only.");
                        Assert.That(at < body, Is.EqualTo(facing == 0), "Behind the body from the front only.");
                        Assert.That(((SpriteComponent.Layer) sprite[at]).Offset, Is.EqualTo(new Vector2(facing + 1, -8) / 32f));
                        Assert.That(((SpriteComponent.Layer) sprite[at]).State.Name, Is.EqualTo("equipped-MOUNT"));
                    });
                });
            }
        }
    }

    /// <summary>A pocket on a part takes what a pocket does, is hidden from a search like one, and drops it with the part.</summary>
    [Test]
    public async Task PocketHoldsASmallItem()
    {
        var slot = WGGearMount.SlotName(_rig.Parts.Count - 1, BodyRigRules.PocketMount);
        await Server.WaitAssertion(() =>
        {
            var rig = _rig.Clone();
            rig.Parts[^1].Mount = BodyRigRules.PocketMount;
            rig.Anchors.RemoveAll(a => a.Slot == BodyRigAnchorSlot.Mount);
            Assert.That(BodyRigRules.Validate(rig.Clone(), BodyRigRules.Limits.Default), Is.Null);
            var hash = ServerBodyRigSystem.Hash(rig);
            Wear(hash);
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(SPlayer, hash, rig);

            var pocket = Slots(true).Single(s => s.Name == slot);
            var pen = Spawn("Pen");
            Assert.Multiple(() =>
            {
                Assert.That(pocket.SlotFlags, Is.EqualTo(SlotFlags.POCKET));
                Assert.That(pocket.StripHidden, Is.True);
                Assert.That(_inventory.CanEquip(SPlayer, Spawn("ClothingBackpack"), slot, out _), Is.False);
                Assert.That(_inventory.CanEquip(SPlayer, Spawn(Saddlebags), slot, out _), Is.False);
                Assert.That(_inventory.TryEquip(SPlayer, pen, slot), Is.True, "It needs no clothes.");
            });

            var bodies = SEntMan.System<SharedBodySystem>();
            var tail = bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Tail).Single().Id;
            var on = bodies.GetParentPartAndSlotOrNull(tail)!.Value;
            Assert.That(bodies.DetachPart(on.Parent, on.Slot, tail), Is.True);
            Assert.That(_inventory.HasSlot(SPlayer, slot), Is.False);
            Assert.That(SEntMan.GetComponent<TransformComponent>(pen).ParentUid, Is.Not.EqualTo(SPlayer));
        });
    }

    /// <summary>Gear made for a mount isn't seen while it is in a pocket.</summary>
    [Test]
    public async Task PocketShowsNothing()
    {
        var slot = WGGearMount.SlotName(_rig.Parts.Count - 1, BodyRigRules.PocketMount);
        var rig = _rig.Clone();
        rig.Parts[^1].Mount = BodyRigRules.PocketMount;
        rig.Anchors.RemoveAll(a => a.Slot == BodyRigAnchorSlot.Mount);
        var hash = ServerBodyRigSystem.Hash(rig);
        await Client.WaitPost(() => CEntMan.System<ClientBodyRigSystem>().Remember(hash, rig));
        await Server.WaitAssertion(() =>
        {
            Wear(hash);
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(SPlayer, hash, rig);
            Assert.That(_inventory.TryEquip(SPlayer, Spawn("WGClothingMountBand"), slot), Is.True);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            Assert.That(CEntMan.System<InventorySystem>().TryGetSlotEntity(CPlayer, slot, out _), Is.True);
            Assert.That(CEntMan.System<SpriteSystem>().LayerMapTryGet((CPlayer, sprite), $"{slot}-gear", out _, false), Is.False);
        });
    }

    [Test]
    public async Task LosingThePartDropsIt()
    {
        var bodies = SEntMan.System<SharedBodySystem>();
        var bags = await Equip();
        EntityUid torso = default;
        await Server.WaitAssertion(() =>
        {
            torso = SEntMan.GetComponent<BodyComponent>(SPlayer).RootContainer.ContainedEntity!.Value;
            Assert.That(bodies.DetachPart(torso, "tail", _tail), Is.True);
            Assert.That(_inventory.HasSlot(SPlayer, _slot), Is.False);
            Assert.That(_inventory.TryGetContainingSlot(bags, out _), Is.False);
            Assert.That(SEntMan.GetComponent<TransformComponent>(bags).ParentUid, Is.Not.EqualTo(SPlayer));
        });

        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var data = CEntMan.GetComponent<InventorySlotsComponent>(CPlayer).SlotData;
            var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            Assert.Multiple(() =>
            {
                Assert.That(Slots(false).Any(s => s.Name == _slot), Is.False);
                Assert.That(data.ContainsKey(_slot), Is.False);
                Assert.That(CEntMan.System<SpriteSystem>().LayerMapTryGet((CPlayer, sprite), $"{_slot}-gear", out _, false), Is.False);
            });
        });

        await Server.WaitAssertion(() => Assert.That(bodies.AttachPart(torso, "tail", _tail), Is.True));
        await RunTicks(10);
        Assert.That(Slots(false).Any(s => s.Name == _slot), Is.True, "The slot comes back with the part.");
        await Equip();
    }

    /// <summary>Whatever takes the mounts off, their slots go and what they hold is dropped.</summary>
    [Test]
    public async Task MountsTakeTheirSlotsAlong()
    {
        var bags = await Equip();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.RemoveComponent<WGGearMountsComponent>(SPlayer), Is.True);
            Assert.That(_inventory.HasSlot(SPlayer, _slot), Is.False);
            Assert.That(_inventory.TryGetContainingSlot(bags, out _), Is.False);
            Assert.That(SEntMan.EntityExists(bags), Is.True);
        });
        await RunTicks(10);
        Assert.That(Slots(false).Any(s => s.Name == _slot), Is.False);
    }

    /// <summary>Limbs that move as a body is made whole again leave its gear on.</summary>
    [Test]
    public async Task RejuvenationKeepsIt()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = _rig.Clone();
            rig.Parts[0].Mount = Pack;
            rig.Parts.Add(new BodyRigPart { Name = "segment", Kind = BodyRigKind.Segment, Parent = 0, Pixels = (byte[]) _rig.Parts[4].Pixels.Clone() });
            rig.Parts.Add(new BodyRigPart { Name = "other", Kind = BodyRigKind.Tail, Parent = rig.Parts.Count - 1, Pixels = (byte[]) _rig.Parts[4].Pixels.Clone() });
            var hash = ServerBodyRigSystem.Hash(rig);
            Wear(hash);
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(SPlayer, hash, rig);

            var bodies = SEntMan.System<SharedBodySystem>();
            var torso = SEntMan.GetComponent<BodyComponent>(SPlayer).RootContainer.ContainedEntity!.Value;
            var tail = bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Tail).Single(t => bodies.GetParentPartOrNull(t.Id) == torso).Id;
            var bags = Spawn(Saddlebags);
            var slot = WGGearMount.SlotName(0, Pack);
            Assert.That(_inventory.TryEquip(SPlayer, bags, slot), Is.True);
            Assert.That(bodies.DetachPart(torso, bodies.GetParentPartAndSlotOrNull(tail)!.Value.Slot, tail), Is.True);

            SEntMan.System<RejuvenateSystem>().PerformRejuvenate(SPlayer);
            Assert.That(bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Tail).Count(), Is.EqualTo(2));
            Assert.That(_inventory.TryGetSlotEntity(SPlayer, slot, out var worn), Is.True);
            Assert.That(worn, Is.EqualTo(bags));
        });
    }

    [Test]
    public async Task GivingTheBodyUpTakesItsMounts()
    {
        var bags = await Equip();
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer, HumanoidCharacterProfile.DefaultWithSpecies("Human"));
            Assert.That(_inventory.HasSlot(SPlayer, _slot), Is.False);
            Assert.That(_inventory.TryGetContainingSlot(bags, out _), Is.False);
        });
        await RunTicks(10);
        Assert.That(Slots(false), Has.Length.EqualTo(Slots(true).Length));
    }
}
