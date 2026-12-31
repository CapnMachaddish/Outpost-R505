using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.CharacterStudio;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.BodyRig;

/// <summary>Items put in boxes and under parts, the kinds of a slot, and garments worn from another side.</summary>
[TestFixture]
[TestOf(typeof(BodyRigFit))]
public sealed class BodyRigItemFitTest
{
    private const int Torso = 0;
    private const int Tail = 1;
    private const int Tip = 2;

    /// <summary>A torso with a tail over its right half and a tip over the end of that.</summary>
    private static BodyRigData Body(int canvas = BodyRigRules.MaxCanvas)
    {
        var rig = new BodyRigData { Canvas = canvas, FrameX = canvas == 64 ? 16 : 0, FrameY = canvas == 64 ? 32 : 0 };
        rig.Parts.Add(Part(rig, BodyRigKind.Torso, -1, 8, 8, 16, 16, 0));
        rig.Parts.Add(Part(rig, BodyRigKind.Tail, Torso, 16, 8, 10, 4, 1));
        rig.Parts.Add(Part(rig, BodyRigKind.None, Tail, 24, 8, 2, 4, 2));
        return rig;
    }

    /// <summary>A block at a place of the human frame.</summary>
    private static BodyRigPart Part(BodyRigData rig, BodyRigKind kind, int parent, int left, int top, int width, int height, int order)
    {
        var part = new BodyRigPart { Kind = kind, Parent = parent, Pixels = Sheet(rig, left, top, width, height) };
        Array.Fill(part.Order, order);
        return part;
    }

    private static byte[] Sheet(BodyRigData rig, int left, int top, int width, int height)
    {
        var sheet = new byte[BodyRigRules.SheetBytes(rig.Canvas)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < width * height; i++)
            {
                sheet.AsSpan(BodyRigRules.PixelIndex(rig.Canvas, f, rig.FrameX + left + i % width, rig.FrameY + top + i / width), 4).Fill(255);
            }
        }

        return sheet;
    }

    /// <summary>An item that fills a block of the 32x32 frame.</summary>
    private static BodyRigItemArt Item(int left, int top, int width, int height)
    {
        var points = new List<Vector2>();
        for (var i = 0; i < width * height; i++)
        {
            points.Add(new Vector2(left + i % width - 15.5f, top + i / width - 15.5f));
        }

        return new BodyRigItemArt(new Vector2(left - 16, top - 16), new Vector2(left + width - 16, top + height - 16), points);
    }

    private static BodyRigAnchor Anchor(BodyRigAnchorSlot slot, BodyRigBox box = default, BodyRigOrder order = BodyRigOrder.None, int beside = -1)
    {
        var anchor = new BodyRigAnchor { Slot = slot };
        Array.Fill(anchor.Boxes, box);
        Array.Fill(anchor.Orders, order);
        Array.Fill(anchor.Beside, beside);
        return anchor;
    }

    /// <summary>Where on the canvas an item's visible pixels end up.</summary>
    private static (float Left, float Top, float Right, float Bottom) Shown(BodyRigData rig, BodyRigAnchorSlot slot, BodyRigItemArt art, params BodyRigAnchor[] anchors)
    {
        var place = BodyRigFit.Settle(rig, slot, BodyRigPlace.Of(rig, slot, 0, new List<BodyRigAnchor>(anchors)), art);
        var corners = new[] { art.Min, art.Max }.Select(corner => place.Put(corner) + (Vector2) place.Move + BodyRigFit.Middle(rig)).ToArray();
        return (Math.Min(corners[0].X, corners[1].X), Math.Min(corners[0].Y, corners[1].Y), Math.Max(corners[0].X, corners[1].X), Math.Max(corners[0].Y, corners[1].Y));
    }

    /// <summary>Gear on a mount is only moved, so nothing is kept that would make its place look otherwise.</summary>
    [Test]
    public void GearOnMountsIsNoItem()
    {
        var rig = Body();
        rig.Parts[Torso].Mount = "WGGearMountPack";
        var anchor = Anchor(BodyRigAnchorSlot.Mount, new BodyRigBox(1, 2, 3, 4), BodyRigOrder.Under, Tail);
        (anchor.Part, anchor.X[0], anchor.View[1], anchor.Levels[2]) = (Torso, 3, 1, BodyRigLevel.Level);
        rig.Anchors.Add(anchor);
        Assert.That(BodyRigFit.IsItem(BodyRigAnchorSlot.Mount), Is.False, "It isn't fitted.");
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        Assert.That((anchor.Boxes[0].IsSet, anchor.Orders[0], anchor.View[1], anchor.Levels[2]), Is.EqualTo((false, BodyRigOrder.None, 0, BodyRigLevel.None)), "What does nothing is dropped.");
        Assert.That(anchor.X[0], Is.EqualTo(3), "It is still moved.");
    }

    [Test]
    public void WithoutABoxNothingChanges()
    {
        var rig = Body();
        var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Head, X = new[] { 3, 0, 0, 0 }, Turn = new[] { 30, 0, 0, 0 }, Scale = 150 };
        var place = BodyRigPlace.Of(rig, BodyRigAnchorSlot.Head, 0, new List<BodyRigAnchor> { anchor, null });
        Assert.That(BodyRigFit.Settle(rig, BodyRigAnchorSlot.Head, place, Item(4, 4, 6, 6)), Is.EqualTo(place), "It is placed as before.");
        Assert.That(place.Size, Is.EqualTo(new Vector2(1.5f, 1.5f)), "It is as large as before.");
        Assert.That(place.Order, Is.EqualTo(BodyRigOrder.None), "It is over the body.");
        Assert.That(anchor.IsFitted, Is.False, "It needs no new version.");
        rig.Anchors.Add(anchor);
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        Assert.That(BodyRigCodec.Encode(rig, false)[4], Is.EqualTo(11), "It is stored as before.");
    }

    [Test]
    public void SmallAndLargeItemsShareABox()
    {
        var rig = Body();
        var small = Item(2, 3, 4, 4);
        var large = Item(6, 1, 20, 28);
        var box = new BodyRigBox(20, 30, 12, 12, BodyRigHold.Bottom);
        foreach (var art in new[] { small, large })
        {
            var (left, _, right, bottom) = Shown(rig, BodyRigAnchorSlot.Back, art, Anchor(BodyRigAnchorSlot.Back, box));
            Assert.That(bottom, Is.EqualTo(42), "It sits on the bottom of the box.");
            Assert.That((left + right) / 2, Is.EqualTo(26).Within(0.5f), "It is in the middle of it.");
            Assert.That(right - left, Is.EqualTo(art.Max.X - art.Min.X), "It keeps its size.");
        }

        // Moved from there by what the anchors say besides.
        var moved = Anchor(BodyRigAnchorSlot.Back, box);
        moved.Y[0] = -3;
        Assert.That(Shown(rig, BodyRigAnchorSlot.Back, small, moved, new BodyRigAnchor { X = new[] { 5, 0, 0, 0 } }), Is.EqualTo((29f, 35f, 33f, 39f)), "Moves come on top.");
        Assert.That(Shown(rig, BodyRigAnchorSlot.Back, small, Anchor(BodyRigAnchorSlot.Back, box with { Hold = BodyRigHold.TopRight })).Item2, Is.EqualTo(30), "Held to the top.");

        // A frame's box takes the place of the body's.
        var frame = Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(0, 0, 4, 4));
        Assert.That(Shown(rig, BodyRigAnchorSlot.Back, small, Anchor(BodyRigAnchorSlot.Back, box), frame), Is.EqualTo((0f, 0f, 4f, 4f)), "The last box counts.");
    }

    /// <summary>A frame can take an item out of the box the standing body has it in, and a later one put it in another.</summary>
    [Test]
    public void FramesTakeBoxesAway()
    {
        var rig = Body();
        var item = Item(2, 3, 4, 4);
        var box = new BodyRigBox(20, 30, 12, 12, BodyRigHold.TopLeft, BodyRigStretch.Fill);
        var standing = Anchor(BodyRigAnchorSlot.Hand, box);
        standing.X[0] = 2;
        var says = Anchor(BodyRigAnchorSlot.Hand, BodyRigBox.NoBox);
        says.Y[0] = 5;
        Assert.Multiple(() =>
        {
            Assert.That(Shown(rig, BodyRigAnchorSlot.Hand, item, standing, new BodyRigAnchor()), Is.EqualTo((22f, 30f, 30f, 38f)), "Saying nothing keeps it.");
            Assert.That(Shown(rig, BodyRigAnchorSlot.Hand, item, standing, says), Is.EqualTo((20f, 40f, 24f, 44f)), "It is where it is without a box, in its own size.");
            Assert.That(Shown(rig, BodyRigAnchorSlot.Hand, item, standing, says, Anchor(BodyRigAnchorSlot.Hand, box)).Left, Is.EqualTo(22), "The last one decides.");
            Assert.That(BodyRigBox.NoBox.IsSet, Is.False, "It isn't a box.");
            Assert.That(BodyRigBox.NoBox.Moved(3, 3, 32).IsNoBox, Is.True, "It is the same on any canvas.");
            Assert.That(BodyRigBox.NoBox.Mirrored(64).IsNoBox, Is.True, "And in a mirror.");
        });

        // It is stored in a frame, and means nothing on a standing body.
        rig.Anchors.Add(Anchor(BodyRigAnchorSlot.Back, BodyRigBox.NoBox));
        rig.Animations.Add(new BodyRigAnimation { Frames = { new BodyRigFrame { Anchors = { Anchor(BodyRigAnchorSlot.Back, BodyRigBox.NoBox) } } } });
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        Assert.That(rig.Anchors[0].Boxes, Is.All.EqualTo(default(BodyRigBox)), "There is nothing to undo.");
        Assert.That(rig.Animations[0].Frames[0].Anchors, Has.Count.EqualTo(1), "It does something.");
        var bytes = BodyRigCodec.Encode(rig, false);
        Assert.That(bytes[4], Is.EqualTo(13), "The version that holds it.");
        var read = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read)!;
        Assert.That(read.Animations[0].Frames[0].Anchors[0].Boxes, Is.All.EqualTo(BodyRigBox.NoBox), "It is read again.");
        Assert.That(BodyRigCodec.Encode(read, false), Is.EqualTo(bytes), "Nothing is lost.");
        rig.Animations.Clear();
        Assert.That(BodyRigCodec.Encode(rig, false)[4], Is.LessThan(13), "Without the frame it is stored as before.");
    }

    /// <summary>What sits on a part goes along as a frame turns it, about a point and with the parts it is attached to.</summary>
    [Test]
    public void FramesTurnWhatPartsCarry()
    {
        var rig = Body();
        var frame = new BodyRigFrame();
        var tail = frame.Ensure(Tail);
        (tail.Turn[0], tail.PivotX[0], tail.PivotY[0], tail.X[0]) = (90, 32, 40, 3);
        Assert.Multiple(() =>
        {
            Assert.That(BodyRigCarry.Of(rig, frame, Torso, 0), Is.EqualTo(default(BodyRigCarry)), "The torso stays.");
            Assert.That(BodyRigCarry.Of(rig, frame, Tail, 1), Is.EqualTo(default(BodyRigCarry)), "The other facings stay.");
            var carry = BodyRigCarry.Of(rig, frame, Tip, 0);
            Assert.That(carry.Turn, Is.EqualTo(90), "The tip hangs from the tail.");
            Assert.That(carry.Put(new Vector2(32, 40)), Is.EqualTo(new Vector2(35, 40)), "The point only moves.");
            Assert.That(carry.Put(new Vector2(32, 30)), Is.EqualTo(new Vector2(45, 40)), "What was above it is to the right.");
        });

        // First the part's own turn, then that of what it is on.
        var torso = frame.Ensure(Torso);
        (torso.Turn[0], torso.PivotX[0], torso.PivotY[0]) = (90, 32, 32);
        var both = BodyRigCarry.Of(rig, frame, Tail, 0);
        Assert.That(both.Turn, Is.EqualTo(180), "Both turn it.");
        Assert.That(both.Put(new Vector2(32, 30)), Is.EqualTo(new Vector2(24, 45)), "The second about its own point.");

        // An item goes along and is turned itself; without a turn it moves as ever.
        var place = new BodyRigPlace { Move = new Vector2i(2, -8), Turn = 10 };
        var carried = place;
        carried.CarryBy(rig, BodyRigAnchorSlot.Head, BodyRigCarry.Of(rig, new BodyRigFrame { Parts = { tail } }, Tail, 0));
        Assert.That(carried.Turn, Is.EqualTo(100), "It is turned.");
        Assert.That(carried.Move, Is.EqualTo(new Vector2i(3, -6)), "About that point.");
        carried = place;
        carried.CarryBy(rig, BodyRigAnchorSlot.Hand, new BodyRigCarry(0, new Vector2(70, 1)));
        Assert.That((carried.Move, carried.Turn), Is.EqualTo((new Vector2i(72, -7), 10)), "It only moves.");
        carried = place;
        carried.CarryBy(rig, BodyRigAnchorSlot.Hand, new BodyRigCarry(180, new Vector2(900, 900)));
        Assert.That(carried.Move, Is.EqualTo(BodyRigRules.Reach(rig, new Vector2i(900, 900))), "No weapon is thrown away.");
    }

    /// <summary>What frames do to things on parts and to cloth is stored, kept in shape by edits, and refused if it makes no sense.</summary>
    [Test]
    public void StoresTurnsOfFrames([Values] BodyRigForm form)
    {
        var rig = Body();
        var frame = new BodyRigFrame();
        var changed = frame.Ensure(Torso);
        (changed.Turn[2], changed.PivotX[2], changed.PivotY[2]) = (-39, 37, 42);
        changed.PivotX[1] = 5;
        changed.Cloth = new BodyRigClothSides();
        changed.Cloth.Set(1, 2, 3, 1);
        changed.Cloth.Set(2, 0, 0, 2);
        rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Sit", Frames = { frame } });
        var anchor = Anchor(BodyRigAnchorSlot.Neck, new BodyRigBox(20, 30, 16, 16, BodyRigHold.Grip, BodyRigStretch.Drape, 31, 40));
        anchor.Levels[1] = BodyRigLevel.Level;
        anchor.Levels[2] = BodyRigLevel.AsDrawn;
        rig.Anchors.Add(anchor);
        frame.Anchors.Add(anchor.Clone());
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        Assert.That((changed.Turn[2], changed.PivotX[1]), Is.EqualTo((321, 0)), "Tidied.");
        Assert.That(changed.Cloth!.Has(2), Is.False, "Turned cloth of no side says nothing.");
        Assert.That((anchor.Levels[1], anchor.Levels[2]), Is.EqualTo((BodyRigLevel.Level, BodyRigLevel.None)), "A standing body has nothing to undo.");

        var bytes = BodyRigCodec.Encode(rig, form);
        Assert.That(bytes[4], Is.EqualTo(13), "The version that holds it.");
        var read = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read)!;
        Assert.That(BodyRigCodec.Encode(read, false), Is.EqualTo(BodyRigCodec.Encode(rig, false)), "Nothing is lost.");
        var back = read.Animations[0].Frames[0];
        Assert.Multiple(() =>
        {
            Assert.That((back.Get(Torso)!.Turn[2], back.Get(Torso)!.PivotX[2], back.Get(Torso)!.PivotY[2]), Is.EqualTo((321, 37, 42)), "Its turn.");
            Assert.That(back.Get(Torso)!.Cloth!.Of(1, 2), Is.EqualTo((2, 1)), "Its cloth.");
            Assert.That(back.Anchors[0].Levels[2], Is.EqualTo(BodyRigLevel.AsDrawn), "A frame can undo that.");
            Assert.That(read.Anchors[0].Boxes[3], Is.EqualTo(new BodyRigBox(20, 30, 16, 16, BodyRigHold.Grip, BodyRigStretch.Drape, 31, 40)), "Its box.");
        });
        for (var length = 11; length < bytes.Length; length += 101)
        {
            Assert.That(BodyRigCodec.Decode(bytes.AsSpan(0, length).ToArray(), BodyRigTestPixels.Read), Is.Null, $"Cut at {length}.");
        }

        // A twin's is mirrored about the middle of the frame, and all of it goes along to another canvas.
        var twin = changed.Clone();
        twin.Mirror(rig.FrameX * 2 + BodyRigRules.FrameSize);
        Assert.That((twin.Turn[3], twin.PivotX[3], twin.PivotY[3], twin.Turn[2]), Is.EqualTo((39, 27, 42, 0)), "West is east in a mirror.");
        Assert.That(twin.Cloth!.Of(1, 3), Is.EqualTo((3, 3)), "So is its cloth.");
        StudioBody.Resize(rig, BodyRigRules.FrameSize);
        Assert.That((changed.PivotX[2], changed.PivotY[2]), Is.EqualTo((21, 10)), "Along with the frame.");
        Assert.That((anchor.Boxes[0].RootX, anchor.Boxes[0].RootY), Is.EqualTo((15, 8)), "And so the root.");
        StudioBody.ResetPart(rig, frame, Torso);
        Assert.That(frame.Parts, Is.Empty, "It stands again.");
        StudioBody.TurnCarried(rig, frame, Torso, 0, 30);
        Assert.That((frame.Get(Torso)!.PivotX[0], frame.Get(Torso)!.PivotY[0]), Is.EqualTo((16, 16)), "About the middle of its art.");

        // What there can't be.
        foreach (var bad in new Action<BodyRigFramePart>[] { part => part.PivotX[0] = 65, part => part.PivotY[0] = -1, part => part.Turn = new int[3], part => part.Cloth = new BodyRigClothSides { From = new int[4] } })
        {
            var wrong = read.Clone();
            bad(wrong.Animations[0].Frames[0].Get(Torso)!);
            Assert.That(BodyRigRules.Validate(wrong, BodyRigRules.Limits.Default), Is.EqualTo("wg-body-rig-error-invalid"), "It makes no sense.");
        }

        // Clothing isn't fitted to what loops.
        var loop = Body();
        var wag = new BodyRigFrame();
        wag.Ensure(Tail).Cloth = new BodyRigClothSides();
        wag.Ensure(Tail).Cloth!.Set(1, 0, 2, 0);
        wag.Ensure(Tail).Y[0] = 1;
        loop.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Loop, Name = "Wag", Part = Tail, Frames = { wag } });
        Assert.That(BodyRigRules.Validate(loop, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        Assert.That(wag.Get(Tail)!.Cloth, Is.Null, "It means nothing there.");
        Assert.That(BodyRigCodec.Encode(loop, false)[4], Is.LessThan(13), "It is stored as before.");
    }

    /// <summary>Each hand tells long weapons and those held in both hands from the rest.</summary>
    [Test]
    public void HandsHaveKinds()
    {
        Assert.That(BodyRigFit.KindsOf(BodyRigAnchorSlot.Hand), Is.EquivalentTo(new[] { BodyRigItemKind.LongWeapon, BodyRigItemKind.ShortWeapon, BodyRigItemKind.WieldedWeapon }), "The kinds.");
        Assert.That(BodyRigFit.KindsOf(BodyRigAnchorSlot.Back), Does.Not.Contain(BodyRigItemKind.WieldedWeapon), "Nothing on the back is held.");
        var rig = Body();
        rig.Parts[Tip].Kind = BodyRigKind.Hand;
        rig.Parts[Tip].Side = BodyRigSide.Right;
        foreach (var kind in new[] { BodyRigItemKind.Any, BodyRigItemKind.LongWeapon, BodyRigItemKind.WieldedWeapon })
        {
            rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand, Part = Tip, Kind = kind, Turn = new[] { 30 * (int) kind, 0, 0, 0 } });
        }

        var frame = new BodyRigFrame();
        frame.EnsureAnchor(BodyRigAnchorSlot.Hand, Tip, BodyRigItemKind.WieldedWeapon).Turn[0] = 5;
        rig.Animations.Add(new BodyRigAnimation { Frames = { frame } });
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        var read = BodyRigCodec.Decode(BodyRigCodec.Encode(rig, false), BodyRigTestPixels.Read)!;
        Assert.That(read.AnchorFor(BodyRigAnchorSlot.Hand, Tip, BodyRigItemKind.WieldedWeapon)!.Turn[0], Is.EqualTo(30 * (int) BodyRigItemKind.WieldedWeapon), "It is read again.");
        Assert.That(read.AnchorFor(BodyRigAnchorSlot.Hand, Tip, BodyRigItemKind.LongWeapon)!.Turn[0], Is.EqualTo(30 * (int) BodyRigItemKind.LongWeapon), "Another place for one hand.");
        Assert.That(read.Animations[0].Frames[0].AnchorFor(BodyRigAnchorSlot.Hand, Tip, BodyRigItemKind.LongWeapon), Is.Null, "The frame is for the one kind.");
        Assert.That(StudioBody.Anchor(read, BodyRigAnchorSlot.Hand, Tip, BodyRigItemKind.LongWeapon).Part, Is.EqualTo(Tip), "It is on its hand.");
        rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Kind = BodyRigItemKind.WieldedWeapon });
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.EqualTo("wg-body-rig-error-invalid"), "Only hands have it.");
    }

    /// <summary>
    /// An item held by its grip has that in the middle of its box however long it is, turned and flipped too, and one
    /// without a grip is held by its middle.
    /// </summary>
    [Test]
    public void ItemsAreHeldByTheirGrip([Values] bool flip, [Values(0, 90, 37)] int turn)
    {
        var rig = Body();
        var knife = Item(10, 14, 6, 2) with { Grip = new Vector2(-5, -1) };
        var sword = Item(10, 14, 20, 2) with { Grip = new Vector2(-5, -1) };
        var anchor = Anchor(BodyRigAnchorSlot.Hand, new BodyRigBox(40, 30, 2, 2, BodyRigHold.Grip));
        Array.Fill(anchor.Turn, turn);
        Array.Fill(anchor.Flips, flip);
        foreach (var item in new[] { knife, sword })
        {
            var place = BodyRigFit.Settle(rig, BodyRigAnchorSlot.Hand, BodyRigPlace.Of(rig, BodyRigAnchorSlot.Hand, 0, new List<BodyRigAnchor> { anchor }), item);
            var held = place.Put(item.Grip!.Value) + (Vector2) place.Move + BodyRigFit.Middle(rig);
            Assert.That((held - new Vector2(41, 31)).Length(), Is.LessThan(0.8f), "Its grip is in the middle, as far as whole pixels go.");
        }

        var toolbox = Item(4, 4, 12, 8);
        if (turn != 37)
        {
            var (left, top, right, bottom) = Shown(rig, BodyRigAnchorSlot.Hand, toolbox, anchor);
            Assert.That(((left + right) / 2, (top + bottom) / 2), Is.EqualTo((41f, 31f)).Within(0.5f), "Without one its middle is.");
        }
    }

    /// <summary>
    /// In a mouth the top of what is held is at the top of the box, however thick it is there and whatever sticks up farther
    /// along it, and its grip is in the middle across.
    /// </summary>
    [Test]
    public void ThickItemsHangUnderAMouth([Values] bool flip, [Values(0, 90)] int turn)
    {
        var rig = Body();
        var shaft = Item(6, 14, 20, 1) with { Grip = new Vector2(-5.5f, -1.5f) };
        var gun = Item(6, 12, 20, 6) with { Grip = new Vector2(-5.5f, 0.5f) };
        // Its sight is out of the mouth, and what closes its gap in it.
        var sighted = gun with { Points = gun.Points.Append(new Vector2(6.5f, -8.5f)).ToList() };
        var closed = gun with { Filled = new List<Vector2> { new(-5.5f, -5.5f), new(-4.5f, -5.5f) } };
        foreach (var (item, higher) in new[] { (shaft, 0), (gun, 0), (sighted, 0), (closed, 1) })
        {
            var anchor = Anchor(BodyRigAnchorSlot.Hand, new BodyRigBox(40, 30, 2, 3, BodyRigHold.Mouth));
            Array.Fill(anchor.Flips, flip);
            Array.Fill(anchor.Turn, turn);
            var place = BodyRigFit.Settle(rig, BodyRigAnchorSlot.Hand, BodyRigPlace.Of(rig, BodyRigAnchorSlot.Hand, 0, new List<BodyRigAnchor> { anchor }), item);
            Vector2 Put(Vector2 point) => place.Put(point) + (Vector2) place.Move + BodyRigFit.Middle(rig);
            var grip = Put(item.Grip!.Value);
            Assert.That(grip.X, Is.EqualTo(41).Within(0.8f), "Its grip is in the mouth.");
            var top = item.Points.Concat(item.Filled ?? new List<Vector2>()).Select(Put).Where(at => Math.Abs(at.X - grip.X) <= 3).Min(at => at.Y) - 0.5f;
            Assert.That(top, Is.EqualTo(30).Within(0.8f), "Its top there is at the top of the box.");
            if (turn == 0)
                Assert.That(item.Points.Select(Put).Where(at => Math.Abs(at.X - grip.X) <= 3).Min(at => at.Y) - 0.5f, Is.EqualTo(30 + higher * 2).Within(0.8f), "What closes its gap counts.");
        }

        var loose = Item(4, 4, 12, 8);
        var (left, high, right, _) = Shown(rig, BodyRigAnchorSlot.Hand, loose, Anchor(BodyRigAnchorSlot.Hand, new BodyRigBox(40, 30, 2, 3, BodyRigHold.Mouth)));
        Assert.That(((left + right) / 2, high), Is.EqualTo((41f, 30f)), "Without a grip it hangs by the middle of its top.");
    }

    /// <summary>
    /// A sword is held in a mouth by its handle, however far its crossguard sticks up beside that, and a gun by its body and not
    /// by its sight. Drawn on a diagonal they are the same once they are level.
    /// </summary>
    [Test]
    public void MouthsHoldWhatIsBetweenTheTeeth([Values] bool flip, [Values] bool diagonal)
    {
        // Along the item, and across it.
        Vector2 At(int along, int across) => diagonal ? new Vector2(along - across + 0.5f, along + across + 0.5f) : new Vector2(along + 0.5f, across + 0.5f);
        BodyRigItemArt Of(IEnumerable<Vector2> drawn, int grip)
        {
            var points = drawn.ToList();
            var half = new Vector2(0.5f, 0.5f);
            return new BodyRigItemArt(points.Aggregate(Vector2.Min) - half, points.Aggregate(Vector2.Max) + half, points, At(grip, 0), BodyRigGrip.LongAxis(points));
        }

        IEnumerable<Vector2> Block(int left, int top, int width, int height) =>
            from along in Enumerable.Range(left, width) from across in Enumerable.Range(top, height) select At(along, across);

        // The crossguard is right beside the grip.
        var sword = Of(Block(-8, 0, 16, 1).Concat(Block(-3, -3, 1, 7)).Distinct(), -4);
        var gun = Of(Block(-8, -2, 16, 3).Concat(Block(-4, -3, 1, 1)), -5);
        var rig = Body();
        var anchor = Anchor(BodyRigAnchorSlot.Hand, new BodyRigBox(40, 30, 2, 3, BodyRigHold.Mouth));
        Array.Fill(anchor.Levels, BodyRigLevel.Level);
        Array.Fill(anchor.Flips, flip);
        // A pixel of art on a diagonal is this far from the next across it.
        var step = diagonal ? MathF.Sqrt(2) : 1;
        foreach (var (item, over, why) in new[] { (sword, 0, "The handle"), (gun, 2, "Its body") })
        {
            Assert.That(Math.Abs(item.Long), Is.EqualTo(diagonal ? 45 : 0).Within(0.01), "It is drawn that way.");
            var place = BodyRigFit.Settle(rig, BodyRigAnchorSlot.Hand, BodyRigPlace.Of(rig, BodyRigAnchorSlot.Hand, 0, new List<BodyRigAnchor> { anchor }), item);
            var held = place.Put(item.Grip!.Value) + (Vector2) place.Move + BodyRigFit.Middle(rig);
            Assert.That(held.X, Is.EqualTo(41).Within(0.8f), "Its grip is in the mouth.");
            Assert.That(held.Y - over * step - 0.5f, Is.EqualTo(30).Within(1.01f), $"{why} is at the top of the box.");
        }
    }

    /// <summary>Whatever way items are drawn, their long sides lie level, or as much off it as the anchor says.</summary>
    [Test]
    public void LongItemsAreLevel([Values] bool flip, [Values(-37, 45, 90, 4)] int drawn)
    {
        var rig = Body();
        var points = new List<Vector2>();
        for (var i = -10; i <= 10; i++)
        {
            points.Add(BodyRigPose.Turned(new Vector2(i, 0), drawn) + new Vector2(3, 2));
        }

        var item = new BodyRigItemArt(
            new Vector2(points.Min(point => point.X), points.Min(point => point.Y)),
            new Vector2(points.Max(point => point.X), points.Max(point => point.Y)), points, new Vector2(3, 2), BodyRigGrip.Axis(points));
        var turnedBy = 0;
        double Lies(params BodyRigAnchor[] anchors)
        {
            var place = BodyRigFit.Settle(rig, BodyRigAnchorSlot.Hand, BodyRigPlace.Of(rig, BodyRigAnchorSlot.Hand, 0, new List<BodyRigAnchor>(anchors)), item);
            Assert.That((place.Put(new Vector2(3, 2)) + (Vector2) place.Move - new Vector2(flip ? -3 : 3, 2)).Length(), Is.LessThan(turnedBy == 0 ? 0.8f : 30), "It is turned where it is held.");
            return BodyRigGrip.Axis(points.Select(point => place.Put(point)).ToList());
        }

        var anchor = Anchor(BodyRigAnchorSlot.Hand);
        Array.Fill(anchor.Levels, BodyRigLevel.Level);
        Array.Fill(anchor.Flips, flip);
        Assert.That(Lies(anchor), Is.EqualTo(drawn == 4 ? flip ? -4 : 4 : 0).Within(1), "It is level, or nearly is anyway.");
        var frame = Anchor(BodyRigAnchorSlot.Hand);
        Array.Fill(frame.Levels, BodyRigLevel.AsDrawn);
        Assert.That(Math.Abs(Lies(anchor, frame)), Is.EqualTo(Math.Abs(drawn)).Within(1), "A frame has it as drawn.");
        turnedBy = anchor.Turn[0] = 30;
        Assert.That(Lies(anchor), Is.EqualTo(30).Within(5), "The anchor's turn goes from there.");
    }

    [Test]
    public void ItemsAreStretchedWithinLimits()
    {
        var rig = Body();
        var item = Item(10, 10, 10, 5);
        (float Width, float Height) Size(BodyRigAnchorSlot slot, BodyRigStretch stretch, int width, int height, int turn = 0)
        {
            var anchor = Anchor(slot, new BodyRigBox(10, 10, width, height, BodyRigHold.Middle, stretch));
            anchor.Turn[0] = turn;
            var (left, top, right, bottom) = Shown(rig, slot, item, anchor);
            return (right - left, bottom - top);
        }

        Assert.Multiple(() =>
        {
            Assert.That(Size(BodyRigAnchorSlot.Head, BodyRigStretch.Fit, 15, 30), Is.EqualTo((15f, 7.5f)), "As large as fits.");
            Assert.That(Size(BodyRigAnchorSlot.Head, BodyRigStretch.Fit, 40, 40), Is.EqualTo((20f, 10f)), "Twice its size at most.");
            Assert.That(Size(BodyRigAnchorSlot.Head, BodyRigStretch.Fit, 2, 2), Is.EqualTo((5f, 2.5f)), "Half its size at least.");
            Assert.That(Size(BodyRigAnchorSlot.Head, BodyRigStretch.Fill, 12, 6), Is.EqualTo((12f, 6f)).Within(0.01f), "It fills the box.");
            Assert.That(Size(BodyRigAnchorSlot.Head, BodyRigStretch.Fill, 10, 10), Is.EqualTo((10f, 7.5f)), "Half as much again one way than the other at most.");
            Assert.That(Size(BodyRigAnchorSlot.Head, BodyRigStretch.Fill, 6, 12, 90), Is.EqualTo((6f, 12f)).Within(0.01f), "Turned, it fills it too.");
            Assert.That(Size(BodyRigAnchorSlot.Head, BodyRigStretch.None, 2, 2), Is.EqualTo((10f, 5f)), "It keeps its size.");
        });

        // What can be a weapon is never drawn smaller than it is.
        foreach (var slot in new[] { BodyRigAnchorSlot.Back, BodyRigAnchorSlot.Belt, BodyRigAnchorSlot.SuitStorage, BodyRigAnchorSlot.Hand })
        {
            foreach (var stretch in new[] { BodyRigStretch.Fit, BodyRigStretch.Fill })
            {
                Assert.That(Size(slot, stretch, 1, 1), Is.EqualTo((10f, 5f)), $"{slot} {stretch}");
                Assert.That(Size(slot, stretch, 1, 10).Height, Is.GreaterThanOrEqualTo(5), $"{slot} {stretch}");
            }
        }
    }

    [Test]
    public void WhatMustBeSeenIsSeen()
    {
        var rig = Body();
        var anchor = Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(60, 60, 4, 4));
        Array.Fill(anchor.X, 64);
        Array.Fill(anchor.Hides, true);
        var (left, top, right, bottom) = Shown(rig, BodyRigAnchorSlot.Back, Item(0, 0, 8, 8), anchor);
        Assert.That((left + right) / 2, Is.LessThanOrEqualTo(64), "Its middle stays on the canvas.");
        Assert.That((top + bottom) / 2, Is.LessThanOrEqualTo(64), "Its middle stays on the canvas.");
        Assert.That(BodyRigPlace.Of(rig, BodyRigAnchorSlot.Back, 0, new List<BodyRigAnchor> { anchor }).Hidden, Is.False, "It can't be hidden from all sides.");
    }

    /// <summary>The tail goes over a strap, and the strap over the torso.</summary>
    [Test]
    public void PartsCoverItems()
    {
        var rig = Body();
        var showing = new[] { true, true, true };
        var middle = BodyRigFit.Middle(rig);
        bool At(byte[] cover, int x, int y) => cover[(rig.FrameY + y) * rig.Canvas + rig.FrameX + x] == byte.MaxValue;

        var over = BodyRigFit.Cover(rig, showing, 0, BodyRigOrder.Over, Torso);
        Assert.Multiple(() =>
        {
            Assert.That(At(over, 18, 9), Is.True, "The tail is over it.");
            Assert.That(At(over, 25, 9), Is.True, "So is what is over the tail.");
            Assert.That(At(over, 10, 9), Is.False, "The torso isn't.");
        });
        var under = BodyRigFit.Cover(rig, showing, 0, BodyRigOrder.Under, Torso);
        Assert.That(At(under, 10, 20), Is.True, "Under the torso it is covered by that too.");
        var tail = BodyRigFit.Cover(rig, showing, 0, BodyRigOrder.Over, Tail);
        Assert.That(At(tail, 18, 9), Is.False, "It is over the tail.");
        Assert.That(At(tail, 25, 9), Is.True, "Not over its tip.");
        Assert.That(BodyRigFit.Cover(rig, showing, 0, BodyRigOrder.Top, Torso), Is.Null, "Nothing covers it.");
        Assert.That(At(BodyRigFit.Cover(rig, new[] { true, true, false }, 0, BodyRigOrder.Over, Tail), 25, 9), Is.False, "A lost part covers nothing.");

        // In a frame, where the frame has the parts.
        var frame = new BodyRigFrame();
        frame.Ensure(Tail).Y = new[] { 10, 10, 10, 10 };
        frame.Ensure(Tip).Pixels = Sheet(rig, 0, 0, 2, 2);
        var posed = BodyRigFit.Cover(rig, showing, 0, BodyRigOrder.Over, Torso, frame, BodyRigPose.Moves(rig, frame));
        Assert.Multiple(() =>
        {
            Assert.That(At(posed, 18, 9), Is.False, "The tail went down.");
            Assert.That(At(posed, 18, 19), Is.True, "It is there now.");
            Assert.That(At(posed, 1, 1), Is.True, "The tip is where it was drawn anew.");
            Assert.That(At(posed, 25, 9), Is.False, "And not where it stood.");
        });

        // The same in a step of a loop, which goes along with the frame.
        var step = new BodyRigFrame();
        step.Ensure(Tail).X = new[] { -4, -4, -4, -4 };
        var loops = new List<(BodyRigFrame, Vector2i[][])> { (step, BodyRigPose.Moves(rig, step)) };
        var wagged = BodyRigFit.Cover(rig, showing, 0, BodyRigOrder.Over, Torso, loops: loops);
        Assert.That(At(wagged, 13, 9), Is.True, "The tail wagged.");
        Assert.That(At(wagged, 25, 9), Is.False, "It is gone from where it was.");

        // A point of an item is covered where its place has it.
        var place = new BodyRigPlace { Turn = 90, Move = new Vector2i(2, -6) };
        var point = new Vector2(-0.5f, -0.5f);
        var there = (middle + place.Put(point) + (Vector2) place.Move).Floored();
        Assert.That(BodyRigFit.CoverAt(rig, over, place, point), Is.EqualTo(over[there.Y * rig.Canvas + there.X]), "Turned and moved.");
    }

    /// <summary>A glassy part lets what is under it show, more where there is less of it, and a weapon under it counts as seen.</summary>
    [Test]
    public void GlassyPartsHideLittle()
    {
        var rig = Body();
        void Fade(int part, byte alpha)
        {
            for (var i = 3; i < rig.Parts[part].Pixels.Length; i += 4)
            {
                rig.Parts[part].Pixels[i] = rig.Parts[part].Pixels[i] > 0 ? alpha : (byte) 0;
            }
        }

        byte At(byte[] cover, int x, int y) => cover[(rig.FrameY + y) * rig.Canvas + rig.FrameX + x];
        byte[] Cover() => BodyRigFit.Cover(rig, new[] { true, true, true }, 0, BodyRigOrder.Over, Torso);
        Fade(Tail, 100);
        Fade(Tip, 1);
        Assert.That(At(Cover(), 18, 9), Is.EqualTo(100), "It hides as much as there is of it.");
        Assert.That(At(Cover(), 25, 9), Is.InRange(100, 101), "Two of them add up.");
        Assert.That(BodyRigFit.MayGoUnder(rig, BodyRigAnchorSlot.Hand, Cover(), default, Item(17, 8, 6, 3)), Is.True, "It is seen through it.");
        Fade(Tail, 200);
        Assert.That(BodyRigFit.MayGoUnder(rig, BodyRigAnchorSlot.Hand, Cover(), default, Item(17, 8, 6, 3)), Is.False, "Through this it isn't.");

        // One at alpha 127 over all of a weapon leaves half of it, and so a quarter of what a solid part hides half of.
        var half = new byte[rig.Canvas * rig.Canvas];
        Array.Fill(half, (byte) 127);
        Assert.That(BodyRigFit.MayGoUnder(rig, BodyRigAnchorSlot.Hand, half, default, Item(0, 0, 8, 4)), Is.True, "Half of it is seen.");
        for (var i = 0; i < half.Length; i++)
        {
            if (i % rig.Canvas % 2 == 0)
                half[i] = byte.MaxValue;
        }

        Assert.That(BodyRigFit.MayGoUnder(rig, BodyRigAnchorSlot.Hand, half, default, Item(0, 0, 8, 4)), Is.False, "A quarter isn't enough.");
        Array.Fill(half, (byte) 171);
        Assert.That(BodyRigFit.MayGoUnder(rig, BodyRigAnchorSlot.Hand, half, default, Item(0, 0, 8, 4)), Is.False, "Nor is it all over, but faint.");
        rig.Parts[Tail].Abilities = BodyRigAbility.Holds;
        Fade(Tip, 255);
        var holders = BodyRigFit.Holders(rig, new[] { true, true, true }, 0);
        Assert.That((At(holders, 18, 9), At(holders, 25, 9), At(holders, 10, 9)), Is.EqualTo(((byte) 200, (byte) 0, (byte) 0)), "What is over a hand isn't it.");
    }

    /// <summary>Cloth in shadow is the facing's own at about half its light, in that facing only.</summary>
    [Test]
    public void ClothCanBeInShadow()
    {
        const int outer = 1;
        const int north = 1;
        var human = new BodyRigHuman(BodyRigTestPixels.HumanSheets());
        var rig = Body();
        Array.Fill(rig.Parts[Torso].Wears, BodyRigWear.Torso);
        rig.Parts[Torso].Cloth.Dark[BodyRigClothSides.Index(outer, north)] = true;
        var baked = BodyRigBaker.Bake(rig, human, BodyRigRules.AllPresent(rig));
        var art = new byte[BodyRigRules.FrameSize * BodyRigRules.FrameSize * 4];
        Array.Fill(art, (byte) 200);
        var sheet = BodyRigFabric.Paint(baked.Maps[outer], baked.Sides[outer]!, _ => art, false, rig.Canvas);
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var at = BodyRigRules.PixelIndex(rig.Canvas, f, rig.FrameX + 12, rig.FrameY + 16);
            Assert.That((sheet[at], sheet[at + 3]), Is.EqualTo(((byte) (f == north ? 110 : 200), (byte) 200)), $"Facing {f}.");
        }

        rig.Parts[Torso].Cloth.Mirror();
        Assert.That(rig.Parts[Torso].Cloth.Dark[BodyRigClothSides.Index(outer, north)], Is.True, "Mirrored it still is.");
    }

    /// <summary>What can be a weapon only goes under parts while enough of it shows.</summary>
    [Test]
    public void WeaponsAreNotHiddenByParts()
    {
        var rig = Body();
        var cover = BodyRigFit.Cover(rig, new[] { true, true, true }, 0, BodyRigOrder.Under, Torso);
        var hidden = Item(10, 14, 6, 6);
        // A quarter of it is off the torso, and then half.
        var peeking = Item(5, 14, 12, 6);
        var showing = Item(2, 14, 12, 6);
        foreach (var slot in new[] { BodyRigAnchorSlot.Hand, BodyRigAnchorSlot.Back, BodyRigAnchorSlot.SuitStorage, BodyRigAnchorSlot.Belt, BodyRigAnchorSlot.Mount })
        {
            Assert.That(BodyRigFit.MayGoUnder(rig, slot, cover, default, hidden), Is.False, $"{slot}: nothing of it would show.");
            Assert.That(BodyRigFit.MayGoUnder(rig, slot, cover, default, peeking), Is.False, $"{slot}: hardly anything would.");
            Assert.That(BodyRigFit.MayGoUnder(rig, slot, cover, default, showing), Is.True, $"{slot}: enough of it does.");
            Assert.That(BodyRigFit.MayGoUnder(rig, slot, cover, default, null), Is.False, $"{slot}: nobody knows.");
        }

        Assert.That(BodyRigFit.MayGoUnder(rig, BodyRigAnchorSlot.Neck, cover, default, hidden), Is.True, "A scarf may be hidden.");
    }

    /// <summary>In the far hand, seen from the near side and flipped, an item points forward, and goes under the trunk only while enough of it shows.</summary>
    [Test]
    public void TheFarHandGoesUnderTheTrunk()
    {
        const int west = 3;
        var rig = Body();
        var cover = BodyRigFit.Cover(rig, new[] { true, true, true }, west, BodyRigOrder.Under, Torso);
        // The trunk starts 8 to the right of the frame's edge.
        foreach (var (left, under) in new[] { (9, true), (22, false) })
        {
            var sword = Item(10, 14, 12, 2) with { Grip = new Vector2(-5, -1) };
            var anchor = Anchor(BodyRigAnchorSlot.Hand, new BodyRigBox(rig.FrameX + left, rig.FrameY + 14, 2, 2, BodyRigHold.Grip), BodyRigOrder.Under, Torso);
            (anchor.View[west], anchor.Flips[west]) = (3, true);
            var place = BodyRigFit.Settle(rig, BodyRigAnchorSlot.Hand, BodyRigPlace.Of(rig, BodyRigAnchorSlot.Hand, west, new List<BodyRigAnchor> { anchor }), sword);
            Assert.That((place.View, place.Flip), Is.EqualTo((3, true)), "It is the other side's, flipped.");
            Vector2 Put(Vector2 point) => place.Put(point) + (Vector2) place.Move + BodyRigFit.Middle(rig);
            Assert.That((Put(sword.Grip!.Value) - new Vector2(rig.FrameX + left + 1, rig.FrameY + 15)).Length(), Is.LessThan(0.8f), "The hand has its grip.");
            Assert.That(Put(sword.Max).X, Is.LessThan(rig.FrameX + left - 5), "Its blade points west.");
            Assert.That(BodyRigFit.MayGoUnder(rig, BodyRigAnchorSlot.Hand, cover, place, sword), Is.EqualTo(under), "A third of it shows, or it isn't hidden.");
        }
    }

    [Test]
    public void StoresFittedItems([Values] BodyRigForm form)
    {
        var rig = Body();
        var satchel = Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(1, 2, 63, 62, BodyRigHold.BottomRight, BodyRigStretch.Fill), BodyRigOrder.Under, Tip);
        satchel.Kind = BodyRigItemKind.Satchel;
        satchel.View[2] = 1;
        rig.Anchors.Add(satchel);
        rig.Anchors.Add(Anchor(BodyRigAnchorSlot.Back, default, BodyRigOrder.Over, Torso));
        rig.Parts[Torso].Cloth.Set(1, 2, 1, 0);
        rig.Parts[Torso].Cloth.Set(3, 3, 0, 3);
        rig.Parts[Torso].Cloth.Dark[BodyRigClothSides.Index(2, 1)] = true;
        var frame = new BodyRigFrame();
        frame.Anchors.Add(Anchor(BodyRigAnchorSlot.Back, default, BodyRigOrder.Top));
        rig.Animations.Add(new BodyRigAnimation { Frames = { frame } });
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        Assert.That(rig.Anchors[0].Kind, Is.EqualTo(BodyRigItemKind.Any), "The anchor for all goes first.");

        var bytes = BodyRigCodec.Encode(rig, form);
        Assert.That(bytes[4], Is.EqualTo(13), "The version that holds it.");
        var read = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read)!;
        Assert.That(read, Is.Not.Null, "It is read again.");
        Assert.That(BodyRigCodec.Encode(read, false), Is.EqualTo(BodyRigCodec.Encode(rig, false)), "Nothing is lost.");
        var back = read.AnchorFor(BodyRigAnchorSlot.Back, -1, BodyRigItemKind.Satchel)!;
        Assert.Multiple(() =>
        {
            Assert.That(back.Boxes[3], Is.EqualTo(new BodyRigBox(1, 2, 63, 62, BodyRigHold.BottomRight, BodyRigStretch.Fill)), "Its box.");
            Assert.That((back.Orders[0], back.Beside[0], back.View[2]), Is.EqualTo((BodyRigOrder.Under, Tip, 1)), "Its order and side.");
            Assert.That(read.AnchorFor(BodyRigAnchorSlot.Back, -1, BodyRigItemKind.Tank)!.Orders[0], Is.EqualTo(BodyRigOrder.Over), "Others go by the one for all.");
            Assert.That(read.Animations[0].Frames[0].AnchorFor(BodyRigAnchorSlot.Back, -1, BodyRigItemKind.Satchel)!.Orders[0], Is.EqualTo(BodyRigOrder.Top), "In a frame too.");
            Assert.That((read.Parts[Torso].Cloth.Of(1, 2), read.Parts[Torso].Cloth.Of(3, 3)), Is.EqualTo(((0, 0), (3, 3))), "Its cloth.");
            Assert.That(read.Parts[Torso].Cloth.Has(0), Is.False, "The uniform is worn as it is.");
            Assert.That(read.Parts[Torso].Cloth.Dark, Is.EqualTo(rig.Parts[Torso].Cloth.Dark), "Its shadows.");
            Assert.That(read.Clone().Parts[Torso].Cloth.Has(1), Is.True, "A copy has it.");
        });
        for (var length = 11; length < bytes.Length; length += 101)
        {
            Assert.That(BodyRigCodec.Decode(bytes.AsSpan(0, length).ToArray(), BodyRigTestPixels.Read), Is.Null, $"Cut at {length}.");
        }
    }

    [Test]
    public void RejectsBadFits()
    {
        void Bad(string why, BodyRigAnchor anchor, bool frame = false)
        {
            var rig = Body();
            if (frame)
                rig.Animations.Add(new BodyRigAnimation { Frames = { new BodyRigFrame { Anchors = { anchor } } } });
            else
                rig.Anchors.Add(anchor);

            Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.EqualTo("wg-body-rig-error-invalid"), why);
        }

        Bad("No such part.", Anchor(BodyRigAnchorSlot.Back, default, BodyRigOrder.Over, 3));
        Bad("No part.", Anchor(BodyRigAnchorSlot.Back, default, BodyRigOrder.Under), true);
        Bad("No such order.", Anchor(BodyRigAnchorSlot.Back, default, (BodyRigOrder) 9, 0));
        Bad("Off the canvas.", Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(60, 0, 5, 5)));
        Bad("Off the canvas.", Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(-1, 0, 5, 5)), true);
        Bad("Without a height.", Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(0, 0, 5, 0)));
        Bad("No such hold.", Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(0, 0, 5, 5, (BodyRigHold) 12)));
        Bad("Too wide to count.", Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(1, 0, int.MaxValue, 5)));
        Bad("No cloaks on the back.", new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Kind = BodyRigItemKind.Cloak });
        Bad("No kinds of hats.", new BodyRigAnchor { Slot = BodyRigAnchorSlot.Head, Kind = BodyRigItemKind.Tank });

        var cloth = Body();
        cloth.Parts[Torso].Cloth.From[0] = 5;
        Assert.That(BodyRigRules.Validate(cloth, BodyRigRules.Limits.Default), Is.EqualTo("wg-body-rig-error-invalid"), "There are four sides.");

        // What means nothing isn't stored.
        var tidy = Body();
        tidy.Anchors.Add(Anchor(BodyRigAnchorSlot.Hair, new BodyRigBox(0, 0, 5, 5), BodyRigOrder.Over, 0));
        tidy.Anchors[0].View[0] = 1;
        tidy.Anchors.Add(Anchor(BodyRigAnchorSlot.Back, default, BodyRigOrder.Top));
        Assert.That(BodyRigRules.Validate(tidy, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        Assert.That(BodyRigCodec.Encode(tidy, false)[4], Is.EqualTo(4), "Hair isn't an item, and a standing body has no order to undo.");
    }

    [Test]
    public void EditsKeepTheFitsRight()
    {
        BodyRigData Fitted()
        {
            var rig = Body();
            rig.Anchors.Add(Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(20, 40, 10, 10, BodyRigHold.Left), BodyRigOrder.Under, Tip));
            rig.Animations.Add(new BodyRigAnimation { Frames = { new BodyRigFrame { Anchors = { Anchor(BodyRigAnchorSlot.Neck, default, BodyRigOrder.Over, Tail) } } } });
            return rig;
        }

        (int Back, int Neck) Beside(BodyRigData rig)
        {
            var neck = rig.Animations[0].Frames[0].Anchors[0];
            var back = rig.Anchors[0];
            return (back.Orders[0] == BodyRigOrder.None ? -1 : back.Beside[0], neck.Orders[0] == BodyRigOrder.None ? -1 : neck.Beside[0]);
        }

        var rig = Fitted();
        StudioBody.Remove(rig, Tail);
        Assert.That(Beside(rig), Is.EqualTo((1, -1)), "The tip moved up, and nothing is beside a part that is gone.");
        rig = Fitted();
        StudioBody.Reorder(rig, Tip, 0);
        Assert.That(Beside(rig), Is.EqualTo((0, 2)), "They go by their new places.");
        rig = Fitted();
        StudioBody.Merge(rig, Tip, Color.White, Color.White);
        Assert.That(Beside(rig), Is.EqualTo((1, 1)), "The tip is part of the tail.");

        // A box goes along with the frame to another canvas.
        rig = Fitted();
        StudioBody.Resize(rig, BodyRigRules.FrameSize);
        Assert.That(rig.Anchors[0].Boxes[0], Is.EqualTo(new BodyRigBox(4, 8, 10, 10, BodyRigHold.Left)), "Down with the canvas.");
        StudioBody.Resize(rig, BodyRigRules.MaxCanvas);
        Assert.That(rig.Anchors[0].Boxes[0], Is.EqualTo(new BodyRigBox(20, 40, 10, 10, BodyRigHold.Left)), "And up again.");
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");

        // Mirrored, a box holds the other side.
        var anchor = rig.Anchors[0];
        anchor.Mirror(rig.FrameX * 2 + BodyRigRules.FrameSize);
        Assert.That(anchor.Boxes[0], Is.EqualTo(new BodyRigBox(34, 40, 10, 10, BodyRigHold.Right)), "About the middle of the frame.");

        // A kind starts as the slot has it, and then goes its own way.
        var kind = StudioBody.Anchor(rig, BodyRigAnchorSlot.Back, -1, BodyRigItemKind.Duffel);
        kind.X[0] = 7;
        Assert.That(kind.Boxes[0], Is.EqualTo(anchor.Boxes[0]), "It starts in the same place.");
        Assert.That(anchor.X[0], Is.Zero, "The others stay.");
        var frame = rig.Animations[0].Frames[0];
        var scarf = StudioBody.FrameAnchor(frame, BodyRigAnchorSlot.Neck, -1, BodyRigItemKind.Scarf);
        Assert.That(scarf.Orders[0], Is.EqualTo(BodyRigOrder.Over), "In a frame too.");
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        Assert.That(frame.Anchors, Has.Count.EqualTo(2), "Both are kept.");
    }

    /// <summary>With the human frame off the middle of the canvas, a mirrored box can leave that: what is left of it is kept, and one with nothing left is none.</summary>
    [Test]
    public void MirroredBoxesStayOnTheCanvas()
    {
        const int east = 2;
        const int west = 3;
        var rig = Body();
        rig.FrameX = 0;
        rig.Parts[Tail].Pixels = Sheet(rig, 16, 8, 10, 4);
        rig.Parts[Tip].Pixels = Sheet(rig, 24, 8, 2, 4);
        rig.Parts[Tail].Abilities = BodyRigAbility.Holds;
        var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand, Part = Tail };
        (anchor.Boxes[east], anchor.Boxes[west]) = (new BodyRigBox(28, 30, 8, 8), new BodyRigBox(40, 30, 8, 8));
        rig.Anchors.Add(anchor);
        var frame = new BodyRigFrame();
        frame.EnsureAnchor(BodyRigAnchorSlot.Hand, Tail).Boxes[east] = new BodyRigBox(30, 20, 8, 8);
        rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Reach", Frames = { frame } });
        Assert.That(BodyRigRules.Validate(StudioDocument.Copy(rig), BodyRigRules.Limits.Default), Is.Null, "It is a good body.");

        var twin = StudioBody.Mirror(rig, Tail, name => name + " 2");
        var mirrored = rig.GetAnchor(BodyRigAnchorSlot.Hand, twin)!;
        Assert.That(mirrored.Boxes[west], Is.EqualTo(new BodyRigBox(0, 30, 4, 8)), "Half of it is left.");
        Assert.That(mirrored.Boxes[east], Is.EqualTo(default(BodyRigBox)), "Nothing is left.");
        Assert.That(rig.Animations[0].Frames[0].GetAnchor(BodyRigAnchorSlot.Hand, twin)!.Boxes[west], Is.EqualTo(new BodyRigBox(0, 20, 2, 8)), "In a frame too.");
        Assert.That(rig.GetAnchor(BodyRigAnchorSlot.Hand, Tail)!.Boxes[west], Is.EqualTo(new BodyRigBox(40, 30, 8, 8)), "The other's stays.");
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It can be saved.");
    }

    /// <summary>What a loop and a pose do to an item is put together before it is rounded to whole pixels, and only once.</summary>
    [Test]
    public void CarriesAreRoundedOnce()
    {
        var rig = Body(BodyRigRules.FrameSize);
        var loop = new BodyRigFrame { Parts = { new BodyRigFramePart { Part = Tail, Turn = new[] { 15, 0, 0, 0 }, PivotX = new[] { 15, 0, 0, 0 }, PivotY = new[] { 16, 0, 0, 0 } } } };
        var pose = new BodyRigFrame { Parts = { new BodyRigFramePart { Part = Torso, Turn = new[] { 15, 0, 0, 0 }, PivotX = new[] { 16, 0, 0, 0 }, PivotY = new[] { 16, 0, 0, 0 } } } };
        var place = new BodyRigPlace { Move = new Vector2i(0, 1) };
        var twice = place;
        twice.CarryBy(rig, BodyRigAnchorSlot.Penis, BodyRigCarry.Of(rig, loop, Tail, 0));
        twice.CarryBy(rig, BodyRigAnchorSlot.Penis, BodyRigCarry.Of(rig, pose, Tail, 0));
        place.CarryBy(rig, BodyRigAnchorSlot.Penis, BodyRigCarry.Of(rig, new[] { loop, null, pose }, Tail, 0));
        Assert.That((place.Move, place.Turn), Is.EqualTo((new Vector2i(-1, 1), 30)), "It is where both together put it.");
        Assert.That(twice.Move, Is.Not.EqualTo(place.Move), "Rounded in between it would be a pixel off.");
        Assert.That(BodyRigCarry.Of(rig, new BodyRigFrame[] { null, null }, Tail, 0), Is.EqualTo(default(BodyRigCarry)), "Standing, nothing carries it.");
    }

    /// <summary>On a trunk that lies down the front of a garment goes along the back, and stays on it in a pose.</summary>
    [Test]
    public void ClothComesFromAnotherSide()
    {
        var human = new BodyRigHuman(BodyRigTestPixels.HumanSheets());
        var rig = new BodyRigData { Canvas = 64, FrameX = 16, FrameY = 32 };
        rig.Parts.Add(Part(rig, BodyRigKind.Torso, -1, 2, 10, 28, 10, 0));
        rig.Parts[0].WearAll(BodyRigWear.Torso);
        const int east = 2;
        const int outer = 1;

        // Each pixel of the garment tells which one it is: its side, column and row.
        byte[] Art(int facing)
        {
            var art = new byte[32 * 32 * 4];
            for (var i = 0; i < 32 * 32; i++)
            {
                (art[i * 4], art[i * 4 + 1], art[i * 4 + 2], art[i * 4 + 3]) = ((byte) (facing + 1), (byte) (i % 32), (byte) (i / 32), 255);
            }

            return art;
        }

        var plain = BodyRigBaker.Bake(rig, human, 1);
        Assert.That(plain.Sides, Is.All.Null, "Other bodies need no pictures.");

        rig.Parts[0].Cloth.Set(outer, east, 1, 1);
        var baked = BodyRigBaker.Bake(rig, human, 1);
        Assert.That(baked.Sides[outer], Is.Not.Null, "No map can do it.");
        Assert.That(baked.Sides[0], Is.Null, "Only that garment is worn so.");
        Assert.That(baked.Maps[0], Is.EqualTo(plain.Maps[0]), "The uniform under it is as it was.");
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < 64 * 64; i++)
            {
                var o = BodyRigRules.PixelIndex(64, f, i % 64, i / 64);
                if (f != east)
                    Assert.That(baked.Maps[outer][o + 3], Is.EqualTo(plain.Maps[outer][o + 3]), "The other facings are as they were.");
            }
        }

        var picture = BodyRigFabric.Paint(baked.Maps[outer], baked.Sides[outer], Art, false, 64);
        (int Side, int X, int Y) At(byte[] sheet, int x, int y)
        {
            var o = BodyRigRules.PixelIndex(64, east, 16 + x, 32 + y);
            Assert.That(sheet[o + 3], Is.EqualTo(255), $"Bare at {x}, {y}.");
            return (sheet[o] - 1, sheet[o + 1], sheet[o + 2]);
        }

        var hip = At(picture, 4, 15);
        var neck = At(picture, 27, 15);
        var back = At(picture, 15, 11);
        var belly = At(picture, 15, 18);
        Assert.Multiple(() =>
        {
            Assert.That(hip.Side, Is.Zero, "It is the front of the garment.");
            Assert.That(neck.Y, Is.LessThan(hip.Y - 3), "Its collar is towards the head.");
            Assert.That(Math.Abs(neck.X - hip.X), Is.LessThan(3), "It lies straight.");
            Assert.That(belly.X, Is.GreaterThan(back.X + 3), "Turned clockwise, its left edge is up.");
            Assert.That(human.Shown[0][neck.Y * 32 + neck.X], Is.Zero, "It is the torso's cloth.");
        });

        // In a frame the cloth goes with the part.
        var frame = new BodyRigFrame();
        frame.Ensure(0).X = new[] { 0, 0, 3, 0 };
        frame.Ensure(0).Y = new[] { 0, 0, -5, 0 };
        var posed = BodyRigBaker.Bake(rig, human, 1, frame);
        var moved = BodyRigFabric.Paint(posed.Maps[outer], posed.Sides[outer], Art, false, 64);
        foreach (var (x, y) in new[] { (4, 15), (15, 11), (15, 18), (24, 14) })
        {
            Assert.That(At(moved, x + 3, y - 5), Is.EqualTo(At(picture, x, y)), "The same cloth is on the same place of it.");
        }

        // A frame can say otherwise, on a part it draws anew too.
        var upright = new BodyRigFrame();
        upright.Ensure(0).Cloth = new BodyRigClothSides();
        upright.Ensure(0).Cloth!.Set(outer, east, east + 1, 0);
        Assert.That(BodyRigBaker.Bake(rig, human, 1, upright).Sides, Is.All.Null, "There it wears its own side.");
        Assert.That(BodyRigBaker.Bake(rig, human, 1, upright).Maps[outer], Is.EqualTo(plain.Maps[outer]), "As if it never had another.");
        Assert.That(rig.Parts[0].Cloth.Of(outer, east), Is.EqualTo((0, 1)), "The standing body keeps it.");

        // A quarter turn within the same side needs no picture.
        rig.Parts[0].Cloth.Set(outer, east, 0, 1);
        Assert.That(BodyRigBaker.Bake(rig, human, 1).Sides, Is.All.Null, "A map does that.");
    }
}
