#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceOni.Weapons;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Maths;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>What is held on a custom body goes by its kind, which changes as a weapon is taken in both hands.</summary>
[TestOf(typeof(ClientBodyRigSystem))]
public sealed class BodyRigItemFitHeldTest : InteractionTest
{
    private const int AnyTurn = 10;
    private const int LongTurn = 20;
    private const int WieldedTurn = 30;
    private const int ShortTurn = 40;

    protected override string PlayerPrototype => "MobHuman";

    private EntityUid _item;

    /// <summary>
    /// A rifle, whose art changes too, a club that has no art of its own for it, weapons that aren't long, and what is no
    /// weapon.
    /// </summary>
    [Test]
    [TestCase("WeaponRifleAk", LongTurn, true)]
    [TestCase("WGOniClub", LongTurn, true)]
    [TestCase("Crowbar", ShortTurn, false)]
    [TestCase("CombatKnife", ShortTurn, false)]
    [TestCase("WeaponPistolMk58", ShortTurn, false)]
    [TestCase("BaseBallBat", ShortTurn, false)]
    [TestCase("LauncherSyringe", ShortTurn, false)]
    [TestCase("WeaponImprovisedPneumaticCannon", LongTurn, false)]
    [TestCase("BriefcaseBrown", AnyTurn, false)]
    [TestCase("ToolboxMechanicalFilled", AnyTurn, false)]
    public async Task HeldItemsGoByKind(string prototype, int turn, bool wields)
    {
        await AddGravity();
        await Wear();
        await Server.WaitAssertion(() =>
        {
            _item = SEntMan.SpawnAttachedTo(prototype, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            // A human may wield it here.
            SEntMan.RemoveComponent<WGOniWeaponComponent>(_item);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(SPlayer, _item, checkActionBlocker: false, animate: false), Is.True, "It is held.");
        });
        await RunTicks(20);
        await Turned(turn, "In one hand.");
        if (!wields)
            return;

        await Wield(true);
        await Turned(WieldedTurn, "In both hands.");
        await Wield(false);
        await Turned(turn, "In one hand again.");
        await Wield(true);
        await Turned(WieldedTurn, "In both hands once more.");
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(SPlayer, _item, checkActionBlocker: false), Is.True, "It is dropped."));
        await RunTicks(20);
        await Client.WaitAssertion(() => Assert.That(CEntMan.GetComponent<HandsComponent>(CPlayer).RevealedLayers.Values.SelectMany(keys => keys), Is.Empty, "Nothing is drawn."));
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(SPlayer, _item, checkActionBlocker: false, animate: false), Is.True, "It is held."));
        await RunTicks(20);
        await Turned(turn, "Picked up, it is in one hand.");
    }

    /// <summary>On a body that says nothing of them, short weapons are held as all items are.</summary>
    [Test]
    public async Task ShortWeaponsCanBeLikeAll()
    {
        await AddGravity();
        await Wear((rig, anchor) =>
        {
            if (anchor.Kind == BodyRigItemKind.ShortWeapon)
                rig.Anchors.Remove(anchor);
        });
        await Server.WaitAssertion(() =>
        {
            _item = SEntMan.SpawnAttachedTo("CombatKnife", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(SPlayer, _item, checkActionBlocker: false, animate: false), Is.True, "It is held.");
        });
        await RunTicks(20);
        await Turned(AnyTurn, "In its hand.");
    }

    /// <summary>
    /// A weapon whose art has a gap where a human's hand is shows whole on a custom body, but for where the body's own hand
    /// is; in both hands and in one, and as drawn once the body is off. What isn't a weapon is as drawn.
    /// </summary>
    [Test]
    [TestCase("WeaponRifleAk", true)]
    [TestCase("ToolboxMechanicalFilled", false)]
    public async Task WeaponsAreWhole(string prototype, bool whole)
    {
        await AddGravity();
        await Wear();
        await Server.WaitAssertion(() =>
        {
            _item = SEntMan.SpawnAttachedTo(prototype, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(SPlayer, _item, checkActionBlocker: false, animate: false), Is.True, "It is held.");
        });
        await RunTicks(20);
        await Shows(whole);
        if (!whole)
            return;

        await Wield(true);
        await Shows(true);
        await Server.WaitPost(() => SEntMan.System<ServerBodyRigSystem>().TakeOff((SPlayer, SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer))));
        await RunTicks(20);
        await Shows(false);
    }

    /// <summary>
    /// A weapon drawn on a diagonal and held level shows a picture of it that is turned already, with a mask of its own, and its
    /// own art again once it is turned another way.
    /// </summary>
    [Test]
    public async Task LevelWeaponsAreTurnedAsPixels([Values("Claymore", "WeaponRifleAk")] string prototype, [Values] bool flip)
    {
        await AddGravity();
        await Wear((rig, anchor) =>
        {
            if (anchor.Kind != BodyRigItemKind.LongWeapon)
                return;

            Array.Clear(anchor.Turn);
            Array.Fill(anchor.Levels, BodyRigLevel.Level);
            Array.Fill(anchor.Flips, flip);
            Array.Fill(anchor.Boxes, new BodyRigBox(rig.FrameX + 14, rig.FrameY + 10, 2, 2, BodyRigHold.Mouth));
            Array.Fill(anchor.Orders, BodyRigOrder.Under);
            Array.Fill(anchor.Beside, rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Head));
        });
        await Server.WaitAssertion(() =>
        {
            _item = SEntMan.SpawnAttachedTo(prototype, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(SPlayer, _item, checkActionBlocker: false, animate: false), Is.True, "It is held.");
        });
        await RunTicks(20);
        await IsSlanted(true);
        if (prototype == "Claymore")
            return;

        await Wield(true);
        await IsSlanted(false);
        await Turned(WieldedTurn, "In both hands.");
        await Wield(false);
        await IsSlanted(true);
    }

    private async Task IsSlanted(bool slanted)
    {
        await Client.WaitAssertion(() =>
        {
            var sprites = CEntMan.System<SpriteSystem>();
            var sprite = new Entity<SpriteComponent?>(CPlayer, CEntMan.GetComponent<SpriteComponent>(CPlayer));
            var keys = CEntMan.GetComponent<HandsComponent>(CPlayer).RevealedLayers.Values.SelectMany(k => k).Where(k => !k.EndsWith("-displacement")).ToList();
            Assert.That(keys, Is.Not.Empty, "It is drawn.");
            foreach (var key in keys)
            {
                Assert.That(sprites.LayerMapTryGet(sprite, key, out var index, false), Is.True, $"There is no layer {key}.");
                var layer = (SpriteComponent.Layer) sprite.Comp![index];
                Assert.That(layer.ActualRsi!.Path.ToString().StartsWith("/WGBodyRig/slant"), Is.EqualTo(slanted), $"It shows {layer.ActualRsi.Path}.");
                Assert.That(layer.ActualState?.StateId.IsValid, Is.True, "It has that state.");
                if (!slanted)
                    continue;

                Assert.That(Math.Abs(Math.IEEERemainder(layer.Rotation.Degrees, 90)), Is.LessThan(0.01), "Only quarters are left to turn.");
                Assert.That(sprites.LayerMapTryGet(sprite, $"{key}-displacement", out var mask, false), Is.True, "The head hides some of it.");
                Assert.That(((SpriteComponent.Layer) sprite.Comp[mask]).Texture?.Size, Is.EqualTo(layer.ActualRsi.Size), "Its mask is as large as it.");
            }
        });
    }

    /// <summary>
    /// The far hand can show an item whole from the near side, flipped and held by its grip, through a mask of what is over it.
    /// </summary>
    [Test]
    [TestCase("BriefcaseBrown")]
    [TestCase("WeaponRifleAk")]
    public async Task TheFarHandShowsTheNearSide(string prototype)
    {
        const int west = 3;
        await AddGravity();
        await Wear((rig, anchor) =>
        {
            var hand = rig.Parts[anchor.Part];
            if (hand.Side != BodyRigSide.Right)
                return;

            Array.Clear(anchor.Turn);
            (anchor.View[west], anchor.Flips[west]) = (3, true);
            (anchor.Orders[west], anchor.Beside[west]) = (BodyRigOrder.Under, rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Torso));
            anchor.Boxes[west] = new BodyRigBox(rig.FrameX + 8, rig.FrameY + 18, 2, 2, BodyRigHold.Grip);
        });
        await Server.WaitAssertion(() =>
        {
            _item = SEntMan.SpawnAttachedTo(prototype, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            var hands = SEntMan.GetComponent<HandsComponent>(SPlayer);
            var right = hands.Hands.Values.First(hand => hand.Location == HandLocation.Right);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(SPlayer, _item, right, checkActionBlocker: false, animate: false), Is.True, "It is held.");
        });
        await RunTicks(20);
        await Client.WaitPost(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            (sprite.EnableDirectionOverride, sprite.DirectionOverride) = (true, Direction.West);
        });
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            var sprites = CEntMan.System<SpriteSystem>();
            var sprite = new Entity<SpriteComponent?>(CPlayer, CEntMan.GetComponent<SpriteComponent>(CPlayer));
            var keys = CEntMan.GetComponent<HandsComponent>(CPlayer).RevealedLayers.Values.SelectMany(k => k).Where(k => !k.EndsWith("-displacement")).ToList();
            Assert.That(keys, Is.Not.Empty, "It is drawn.");
            sprites.LayerMapTryGet(sprite, keys[0], out var index, false);
            var layer = (SpriteComponent.Layer) sprite.Comp![index];
            Assert.That(layer.DirOffset, Is.EqualTo(SpriteComponent.DirectionOffset.Flip), "It is seen from the east,");
            Assert.That(layer.Scale.X, Is.LessThan(0), "flipped.");
            Assert.That(sprites.LayerMapTryGet(sprite, $"{keys[0]}-displacement", out var mask, false), Is.True, "The body hides some of it.");
            Assert.That(((SpriteComponent.Layer) sprite.Comp[mask]).Texture?.Size, Is.EqualTo(layer.ActualRsi!.Size), "Its mask is as large as it.");
            sprite.Comp.EnableDirectionOverride = false;
        });
    }

    /// <summary>
    /// A weapon in both hands goes to its place between them, but one whose art has a single hand on it to where that hand
    /// holds things.
    /// </summary>
    [Test]
    [TestCase("WeaponSubMachineGunC20r", true)]
    [TestCase("WeaponRifleAk", false)]
    public async Task WieldedWeaponsGoByTheHandOnThem(string prototype, bool single)
    {
        const int between = 2;
        const int paw = 16;
        await AddGravity();
        await Wear((rig, anchor) =>
        {
            Array.Clear(anchor.Turn);
            Array.Fill(anchor.Boxes, new BodyRigBox(rig.FrameX + 14, rig.FrameY + (anchor.Kind == BodyRigItemKind.WieldedWeapon ? between : paw), 2, 2, BodyRigHold.Mouth));
        });
        await Server.WaitAssertion(() =>
        {
            _item = SEntMan.SpawnAttachedTo(prototype, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            var hands = SEntMan.GetComponent<HandsComponent>(SPlayer);
            var right = hands.Hands.Values.First(hand => hand.Location == HandLocation.Right);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(SPlayer, _item, right, checkActionBlocker: false, animate: false), Is.True, "It is held.");
        });
        await RunTicks(20);
        float height = 0;
        async Task Look()
        {
            await Client.WaitPost(() =>
            {
                var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
                (sprite.EnableDirectionOverride, sprite.DirectionOverride) = (true, Direction.South);
            });
            await RunTicks(5);
            await Client.WaitAssertion(() =>
            {
                var sprites = CEntMan.System<SpriteSystem>();
                var clicks = Client.ResolveDependency<Content.Client.Clickable.IClickMapManager>();
                var sprite = new Entity<SpriteComponent?>(CPlayer, CEntMan.GetComponent<SpriteComponent>(CPlayer));
                var key = CEntMan.GetComponent<HandsComponent>(CPlayer).RevealedLayers.Values.SelectMany(k => k).First(k => !k.EndsWith("-displacement"));
                sprites.LayerMapTryGet(sprite, key, out var index, false);
                var layer = (SpriteComponent.Layer) sprite.Comp![index];
                var size = layer.ActualRsi!.Size;
                var top = Enumerable.Range(0, size.X * size.Y).Where(i => clicks.IsOpaque(layer.ActualRsi, layer.State, RsiDirection.South, 0, new Vector2i(i % size.X, i / size.X))).Min(i => i / size.X);
                height = top - layer.Offset.Y * 32 + 16 - size.Y / 2f;
            });
        }

        await Look();
        Assert.That(height, Is.GreaterThan(paw - 8), "In one hand it is at the paw.");
        await Wield(true);
        await Look();
        // A sight may stick up a little over where it is held.
        Assert.That(height, single ? Is.EqualTo(paw).Within(4) : Is.EqualTo(between).Within(4), "In both.");
        await Client.WaitPost(() => CEntMan.GetComponent<SpriteComponent>(CPlayer).EnableDirectionOverride = false);
    }

    /// <summary>
    /// A weapon in both hands that some facings hold by one can't be hidden by one place where the other shows it: it is seen
    /// from some side whatever either says.
    /// </summary>
    [Test]
    public async Task WieldedWeaponsAreSeenFromSomeSide()
    {
        // The rifle has one hand on it from the front, and both from the east.
        const int south = 0;
        const int east = 2;
        await AddGravity();
        await Wear((rig, anchor) =>
        {
            Array.Clear(anchor.Turn);
            Array.Fill(anchor.Boxes, new BodyRigBox(rig.FrameX + 14, rig.FrameY + 14, 2, 2, BodyRigHold.Grip));
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                anchor.Hides[f] = f != (anchor.Kind == BodyRigItemKind.WieldedWeapon ? south : east);
            }
        });
        await Server.WaitAssertion(() =>
        {
            _item = SEntMan.SpawnAttachedTo("WeaponSubMachineGunC20r", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            var hands = SEntMan.GetComponent<HandsComponent>(SPlayer);
            var right = hands.Hands.Values.First(hand => hand.Location == HandLocation.Right);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(SPlayer, _item, right, checkActionBlocker: false, animate: false), Is.True, "It is held.");
        });
        await RunTicks(20);
        await Wield(true);
        var seen = new List<Direction>();
        foreach (var facing in new[] { Direction.South, Direction.North, Direction.East, Direction.West })
        {
            await Client.WaitPost(() =>
            {
                var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
                (sprite.EnableDirectionOverride, sprite.DirectionOverride) = (true, facing);
            });
            await RunTicks(5);
            await Client.WaitAssertion(() =>
            {
                var sprites = CEntMan.System<SpriteSystem>();
                var sprite = new Entity<SpriteComponent?>(CPlayer, CEntMan.GetComponent<SpriteComponent>(CPlayer));
                var key = CEntMan.GetComponent<HandsComponent>(CPlayer).RevealedLayers.Values.SelectMany(k => k).First(k => !k.EndsWith("-displacement"));
                sprites.LayerMapTryGet(sprite, key, out var index, false);
                if (((SpriteComponent.Layer) sprite.Comp![index]).CopyToShaderParameters == null)
                    seen.Add(facing);
            });
        }

        await Client.WaitPost(() => CEntMan.GetComponent<SpriteComponent>(CPlayer).EnableDirectionOverride = false);
        Assert.That(seen, Is.Not.Empty, "Nobody could see it.");
    }

    /// <summary>Cases and bags hang from their handle, upright, in every facing; weapons are laid level.</summary>
    [Test]
    [TestCase("ToolboxMechanicalFilled", true)]
    [TestCase("BriefcaseBrown", true)]
    [TestCase("MedkitFilled", true)]
    [TestCase("WeaponPistolMk58", false)]
    public async Task CasesHangFromTheirHandle(string prototype, bool hangs)
    {
        const int left = 6;
        const int top = 12;
        await AddGravity();
        await Wear((rig, anchor) =>
        {
            Array.Clear(anchor.Turn);
            Array.Fill(anchor.Levels, BodyRigLevel.Level);
            Array.Fill(anchor.Boxes, new BodyRigBox(rig.FrameX + left, rig.FrameY + top, 2, 2, BodyRigHold.Grip));
        });
        await Server.WaitAssertion(() =>
        {
            _item = SEntMan.SpawnAttachedTo(prototype, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(SPlayer, _item, checkActionBlocker: false, animate: false), Is.True, "It is held.");
        });
        await RunTicks(20);
        var clicks = Client.ResolveDependency<Content.Client.Clickable.IClickMapManager>();
        foreach (var (facing, side) in new[] { (Direction.South, 0), (Direction.North, 1), (Direction.East, 2), (Direction.West, 3) })
        {
            await Client.WaitPost(() =>
            {
                var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
                (sprite.EnableDirectionOverride, sprite.DirectionOverride) = (true, facing);
            });
            await RunTicks(5);
            await Client.WaitAssertion(() =>
            {
                var sprites = CEntMan.System<SpriteSystem>();
                var sprite = new Entity<SpriteComponent?>(CPlayer, CEntMan.GetComponent<SpriteComponent>(CPlayer));
                var key = CEntMan.GetComponent<HandsComponent>(CPlayer).RevealedLayers.Values.SelectMany(k => k).First(k => !k.EndsWith("-displacement"));
                sprites.LayerMapTryGet(sprite, key, out var index, false);
                var layer = (SpriteComponent.Layer) sprite.Comp![index];
                if (!hangs)
                {
                    // Its layer is turned, or its picture is already.
                    var turned = layer.ActualRsi!.Path.ToString().StartsWith("/WGBodyRig/slant") || Math.Abs(layer.Rotation.Degrees) > 10;
                    Assert.That(turned, Is.True, $"{facing}: it is turned level.");
                    return;
                }

                Assert.That(layer.Rotation.Degrees, Is.Zero.Within(0.01), $"{facing}: it hangs as drawn.");
                var size = layer.ActualRsi!.Size;
                var shown = Enumerable.Range(0, size.X * size.Y).Select(i => new Vector2i(i % size.X, i / size.X))
                    .Where(at => clicks.IsOpaque(layer.ActualRsi, layer.State, (RsiDirection) side, 0, at)).ToList();
                Assert.That(shown, Is.Not.Empty, $"{facing}: it is drawn.");
                var (x, y) = (layer.Offset.X * 32 + 16 - size.X / 2f, -layer.Offset.Y * 32 + 16 - size.Y / 2f);
                Assert.That(shown.Min(at => at.Y) + y, Is.EqualTo(top).Within(0.01), $"{facing}: its top is in the hand.");
                Assert.That((shown.Min(at => at.X) + shown.Max(at => at.X) + 1) / 2f + x, Is.EqualTo(left + 1).Within(0.51), $"{facing}: the middle of its width is.");
            });
        }

        await Client.WaitPost(() => CEntMan.GetComponent<SpriteComponent>(CPlayer).EnableDirectionOverride = false);
    }

    private async Task Shows(bool whole)
    {
        await Client.WaitAssertion(() =>
        {
            var sprites = CEntMan.System<SpriteSystem>();
            var sprite = new Entity<SpriteComponent?>(CPlayer, CEntMan.GetComponent<SpriteComponent>(CPlayer));
            var keys = CEntMan.GetComponent<HandsComponent>(CPlayer).RevealedLayers.Values.SelectMany(k => k).ToList();
            Assert.That(keys, Is.Not.Empty, "It is drawn.");
            foreach (var key in keys.Where(key => !key.EndsWith("-displacement")))
            {
                Assert.That(sprites.LayerMapTryGet(sprite, key, out var index, false), Is.True, $"There is no layer {key}.");
                var layer = (SpriteComponent.Layer) sprite.Comp![index];
                Assert.That(layer.ActualRsi!.Path.ToString().StartsWith("/WGBodyRig/whole"), Is.EqualTo(whole), $"It shows {layer.ActualRsi.Path}.");
                Assert.That(keys.Contains($"{key}-displacement"), Is.EqualTo(whole), "Its mask is beside it, and goes with it.");
            }
        });
    }

    private async Task Wield(bool wield)
    {
        await RunTicks(60);
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<SharedWieldableSystem>();
            var wieldable = SEntMan.GetComponent<WieldableComponent>(_item);
            Assert.That(wield ? system.TryWield(_item, wieldable, SPlayer) : system.TryUnwield(_item, wieldable, SPlayer), Is.True, $"Wielding: {wield}.");
        });
        await RunTicks(20);
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.GetComponent<WieldableComponent>(CEntMan.GetEntity(SEntMan.GetNetEntity(_item))).Wielded, Is.EqualTo(wield), "The client knows."));
    }

    private async Task Turned(int degrees, string why)
    {
        await Client.WaitAssertion(() =>
        {
            var sprites = CEntMan.System<SpriteSystem>();
            var sprite = new Entity<SpriteComponent?>(CPlayer, CEntMan.GetComponent<SpriteComponent>(CPlayer));
            var keys = CEntMan.GetComponent<HandsComponent>(CPlayer).RevealedLayers.Values.SelectMany(k => k).Where(k => !k.EndsWith("-displacement")).ToList();
            Assert.That(keys, Is.Not.Empty, "It is drawn.");
            foreach (var key in keys)
            {
                Assert.That(sprites.LayerMapTryGet(sprite, key, out var index, false), Is.True, $"There is no layer {key}.");
                Assert.That(((SpriteComponent.Layer) sprite.Comp![index]).Rotation.Degrees, Is.EqualTo(-degrees).Within(0.01), $"{why} {key}");
            }
        });
    }

    /// <summary>Has the player wear a human body that turns each kind of held item another way.</summary>
    private async Task Wear(Action<BodyRigData, BodyRigAnchor>? change = null)
    {
        BodyRigData rig = default!;
        await Client.WaitPost(() => rig = CEntMan.System<ClientBodyRigSystem>().Template("Human", Sex.Male)!.Clone());
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            if (rig.Parts[i].Kind != BodyRigKind.Hand)
                continue;

            foreach (var (kind, turn) in new[] { (BodyRigItemKind.Any, AnyTurn), (BodyRigItemKind.LongWeapon, LongTurn), (BodyRigItemKind.ShortWeapon, ShortTurn), (BodyRigItemKind.WieldedWeapon, WieldedTurn) })
            {
                var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand, Part = i, Kind = kind };
                Array.Fill(anchor.Turn, turn);
                rig.Anchors.Add(anchor);
                change?.Invoke(rig, anchor);
            }
        }

        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        var hash = ServerBodyRigSystem.Hash(rig);
        await Client.WaitPost(() => CEntMan.System<ClientBodyRigSystem>().Remember(hash, rig));
        await Server.WaitPost(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.BodyRig = hash;
            SEntMan.Dirty(SPlayer, humanoid);
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(SPlayer, hash, rig);
        });
        await RunTicks(20);
        await Client.WaitAssertion(() => Assert.That(CEntMan.System<ClientBodyRigSystem>().IsWorn(CPlayer), Is.True, "The body is worn."));
    }
}
