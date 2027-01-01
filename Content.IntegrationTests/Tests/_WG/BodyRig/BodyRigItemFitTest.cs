#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client.Inventory;
using Content.Client.Lobby;
using Content.IntegrationTests.Pair;
using Content.Shared._WG.BodyRig;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>What a doll's sprite makes of items that are fitted to its custom body.</summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[TestOf(typeof(ClientBodyRigSystem))]
public sealed class BodyRigItemFitTest
{
    private const int East = 2;

    private TestPair _pair = default!;
    private EntityUid _doll;
    private EntityUid _item;
    private string _key = default!;

    [SetUp]
    public async Task SetUp()
    {
        _pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
    }

    [TearDown]
    public async Task TearDown()
    {
        await _pair.Client.WaitPost(() =>
        {
            _pair.Client.EntMan.DeleteEntity(_item);
            _pair.Client.EntMan.DeleteEntity(_doll);
            _pair.Client.System<ClientBodyRigSystem>().ForgetLocal(_key);
        });
        await _pair.CleanReturnAsync();
    }

    /// <summary>Puts an item and then a body on a doll that faces east, the human one as it is changed here.</summary>
    private async Task Dress(string prototype, string slot, Action<BodyRigData> change)
    {
        var client = _pair.Client;
        var bodies = client.System<ClientBodyRigSystem>();
        await client.WaitPost(() =>
        {
            var lobby = client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();
            _doll = lobby.LoadProfileEntity(HumanoidCharacterProfile.DefaultWithSpecies("Human"), null, false);
            _item = client.EntMan.Spawn(prototype, MapCoordinates.Nullspace);
            Assert.That(client.System<InventorySystem>().TryEquip(_doll, _item, slot, silent: true, force: true), Is.True, "It is worn.");
            var rig = bodies.Template("Human", Sex.Male)!.Clone();
            change(rig);
            Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
            _key = bodies.RegisterLocal(rig);
            var humanoid = client.EntMan.GetComponent<HumanoidAppearanceComponent>(_doll);
            humanoid.BodyRig = _key;
            humanoid.BodyRigPresent = ulong.MaxValue;
            bodies.Refresh(_doll);
            bodies.SetFacing(_doll, Direction.East);
        });
        await _pair.RunTicksSync(5);
        await client.WaitPost(() => Assert.That(bodies.IsWorn(_doll), Is.True, "The doll wears the body."));
    }

    /// <summary>
    /// A body that can't be drawn is logged, and throws in nobody's face: neither where it is put on, nor as it turns, nor
    /// so that others stand still.
    /// </summary>
    [Test]
    public async Task BrokenBodiesStopNobody()
    {
        var client = _pair.Client;
        var bodies = client.System<ClientBodyRigSystem>();
        await Dress("ClothingBackpack", "back", rig => rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, X = new[] { 0, 0, 3, 0 } }));
        var failure = _pair.ClientLogHandler.FailureLevel;
        _pair.ClientLogHandler.FailureLevel = null;
        EntityUid other = default;
        string key = null!;
        try
        {
            await client.WaitPost(() =>
            {
                Assert.That(bodies.TryGetWorn(_doll, out var broken), Is.True, "It is drawn.");
                broken!.Rig.Anchors[0].X = Array.Empty<int>();
                var lobby = client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();
                other = lobby.LoadProfileEntity(HumanoidCharacterProfile.DefaultWithSpecies("Human"), null, false);
                var rig = bodies.Template("Human", Sex.Male)!.Clone();
                var frame = new BodyRigFrame();
                frame.Ensure(rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Head)).Y[0] = 1;
                rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Nod", Frames = { frame } });
                Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
                key = bodies.RegisterLocal(rig);
                var humanoid = client.EntMan.GetComponent<HumanoidAppearanceComponent>(other);
                (humanoid.BodyRig, humanoid.BodyRigPresent) = (key, ulong.MaxValue);
                bodies.Refresh(other);
                bodies.ShowFrames(other, BodyRigTrigger.Pose, 0);
                bodies.SetFacing(_doll, Direction.South);
            });
            await _pair.RunTicksSync(10);
            await client.WaitAssertion(() =>
            {
                Assert.That(bodies.PoseOf(other), Is.Not.Null, "The other one still moves.");
                Assert.That(() => bodies.Refresh(_doll), Throws.Nothing, "It is put on again.");
            });
        }
        finally
        {
            _pair.ClientLogHandler.FailureLevel = failure;
            await client.WaitPost(() =>
            {
                client.EntMan.DeleteEntity(other);
                bodies.ForgetLocal(key);
            });
        }
    }

    /// <summary>A part that does nothing over the trunk, and a loop of so many frames that moves it.</summary>
    private static int Dangle(BodyRigData rig, int index, int frames)
    {
        var part = new BodyRigPart
        {
            Name = $"Dangle {index}",
            Kind = BodyRigKind.None,
            Parent = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso),
            Pixels = new byte[BodyRigRules.SheetBytes(rig.Canvas)],
        };
        part.WearAll(BodyRigWear.None);
        Array.Fill(part.Order, 40 + index);
        for (var i = 0; i < 9; i++)
        {
            part.Pixels.AsSpan(BodyRigRules.PixelIndex(rig.Canvas, East, 8 + index * 2 + i % 3, 10 + i / 3), 4).Fill(255);
        }

        rig.Parts.Add(part);
        var loop = new BodyRigAnimation { Trigger = BodyRigTrigger.Loop, Name = part.Name, Part = rig.Parts.Count - 1, When = BodyRigWhen.Always };
        for (var i = 0; i < frames; i++)
        {
            var frame = new BodyRigFrame { Time = BodyRigRules.MinFrameTime };
            frame.Ensure(rig.Parts.Count - 1).Y[East] = i + 1;
            loop.Frames.Add(frame);
        }

        rig.Animations.Add(loop);
        return rig.Parts.Count - 1;
    }

    /// <summary>
    /// Loops of different lengths hardly ever show the same steps again. However many play, only a few covers and masks are
    /// made each time the screen is drawn, and none for loops that go nowhere near an item.
    /// </summary>
    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public async Task LoopsMakeFewMasks(bool covering)
    {
        var items = new[] { ("ClothingBackpack", "back"), ("ClothingBeltUtility", "belt"), ("ClothingNeckScarfStripedRed", "neck"), ("ClothingHeadHatBeret", "head"), ("ClothingMaskGas", "mask"), ("ClothingEyesGlassesSunglasses", "eyes") };
        var more = new List<EntityUid>();
        await Dress(items[0].Item1, items[0].Item2, rig =>
        {
            var dangles = Enumerable.Range(0, BodyRigCaps.Ordinary.Loops).Select(i => Dangle(rig, i, Math.Min(3 + i, 7))).ToList();
            var slots = new[] { BodyRigAnchorSlot.Back, BodyRigAnchorSlot.Belt, BodyRigAnchorSlot.Neck, BodyRigAnchorSlot.Head, BodyRigAnchorSlot.Mask, BodyRigAnchorSlot.Eyes };
            foreach (var slot in slots)
            {
                var anchor = new BodyRigAnchor { Slot = slot };
                (anchor.Orders[East], anchor.Beside[East]) = (BodyRigOrder.Under, covering ? dangles[Array.IndexOf(slots, slot)] : dangles[^1]);
                rig.Anchors.Add(anchor);
            }
        });
        var client = _pair.Client;
        var bodies = client.System<ClientBodyRigSystem>();
        await client.WaitPost(() =>
        {
            foreach (var (prototype, slot) in items.Skip(1))
            {
                more.Add(client.EntMan.Spawn(prototype, MapCoordinates.Nullspace));
                Assert.That(client.System<InventorySystem>().TryEquip(_doll, more[^1], slot, silent: true, force: true), Is.True, $"{prototype} is worn.");
            }
        });
        await _pair.RunTicksSync(30);
        Assert.That(bodies.TryGetWorn(_doll, out var variant), Is.True, "It is drawn.");
        Assert.That(variant!.Baked.Looped, Has.Count.EqualTo(BodyRigCaps.Ordinary.Loops), "All loops play.");
        var most = 0;
        for (var i = 0; i < 90; i++)
        {
            var before = variant.Covers.Count + variant.Masks.Count;
            await _pair.RunTicksSync(1);
            most = Math.Max(most, variant.Covers.Count + variant.Masks.Count - before);
        }

        await client.WaitPost(() => more.ForEach(item => client.EntMan.DeleteEntity(item)));
        Assert.That(variant.Covers, Is.Not.Empty, "Something hides them.");
        if (covering)
            Assert.That(most, Is.InRange(1, 5), "Only a few are made at once.");
        else
            Assert.That(variant.Covers.Count, Is.LessThanOrEqualTo(3 + BodyRigCaps.Ordinary.Loops), "Only the steps of the one loop over them count.");
    }

    /// <summary>Has the client make no more than so many covers and masks each time the screen is drawn.</summary>
    private Task Make(int most)
    {
        return _pair.Client.WaitPost(() => typeof(ClientBodyRigSystem).GetField("_mostMade", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(_pair.Client.System<ClientBodyRigSystem>(), most));
    }

    /// <summary>What a layer shows as its mask while nothing hides it. Without graphics no two white textures are the same.</summary>
    private async Task<Texture> White()
    {
        Texture white = null!;
        await _pair.Client.WaitPost(() => white = (Texture) typeof(ClientBodyRigSystem).GetProperty("NoMask", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(_pair.Client.System<ClientBodyRigSystem>())!);
        return white;
    }

    private string WornKey(string slot)
    {
        return _pair.Client.EntMan.GetComponent<InventorySlotsComponent>(_doll).VisualLayerKeys[slot].First(key => !key.EndsWith("-displacement"));
    }

    /// <summary>
    /// While none can be made, a weapon keeps its mask as long as the same side of it shows. That of another side could hide
    /// all of this one, so it is shown whole until it has its own.
    /// </summary>
    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public async Task MasksAreForOneSide(bool turns)
    {
        await Dress("WeaponRifleAk", "back", rig =>
        {
            var part = Dangle(rig, 0, 3);
            rig.Animations.Clear();
            var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back };
            (anchor.Orders[East], anchor.Beside[East]) = (BodyRigOrder.Under, part);
            rig.Anchors.Add(anchor);
            var frame = new BodyRigFrame();
            var posed = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back };
            posed.X[East] = 1;
            if (turns)
                (posed.View[East], posed.Flips[East]) = (4, true);

            frame.Anchors.Add(posed);
            rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Turned", Play = BodyRigPlay.Hold, Frames = { frame } });
        });
        await _pair.RunTicksSync(10);
        var bodies = _pair.Client.System<ClientBodyRigSystem>();
        var mask = $"{WornKey("back")}-displacement";
        var white = await White();
        var standing = Layer(mask).Texture;
        Assert.That(standing, Is.Not.Null.And.Not.SameAs(white), "Some of it is hidden.");
        await Make(0);
        try
        {
            await _pair.Client.WaitPost(() => bodies.ShowFrames(_doll, BodyRigTrigger.Pose, 0));
            await _pair.RunTicksSync(10);
            Assert.That(bodies.PoseOf(_doll), Is.Not.Null, "It is posed.");
            Assert.That(Layer(mask).Texture, Is.SameAs(turns ? white : standing), "What another side had isn't kept.");
        }
        finally
        {
            await Make(4);
        }

        await _pair.RunTicksSync(10);
        Assert.That(Layer(mask).Texture, Is.Not.SameAs(white).And.Not.SameAs(standing), "It has its own now.");
    }

    /// <summary>A body that leaves sight before the mask of what it wears is made gets it once it is back.</summary>
    [Test]
    public async Task MasksWaitOutOfSight()
    {
        var white = await White();
        var meta = _pair.Client.System<MetaDataSystem>();
        await Make(0);
        try
        {
            await Dress("WeaponRifleAk", "back", rig =>
            {
                var part = Dangle(rig, 0, 3);
                rig.Animations.Clear();
                var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back };
                (anchor.Orders[East], anchor.Beside[East]) = (BodyRigOrder.Under, part);
                rig.Anchors.Add(anchor);
            });
            await _pair.RunTicksSync(5);
            await _pair.Client.WaitPost(() => meta.AddFlag(_doll, MetaDataFlags.Detached));
        }
        finally
        {
            await Make(4);
        }

        var mask = $"{WornKey("back")}-displacement";
        await _pair.RunTicksSync(5);
        Assert.That(Layer(mask).Texture, Is.SameAs(white), "Nothing is made for one that nobody sees.");
        await _pair.Client.WaitPost(() => meta.RemoveFlag(_doll, MetaDataFlags.Detached));
        await _pair.RunTicksSync(5);
        Assert.That(Layer(mask).Texture, Is.Not.SameAs(white), "It is made now.");
    }

    /// <summary>However much is made for hats and the like under loops, a weapon has its mask within a few draws.</summary>
    [Test]
    public async Task WeaponsDontWaitBehindHats()
    {
        var others = new[]
        {
            ("ClothingHeadHatBeret", "head"), ("ClothingMaskGas", "mask"), ("ClothingEyesGlassesSunglasses", "eyes"), ("ClothingHeadsetGrey", "ears"),
            ("ClothingNeckScarfStripedRed", "neck"), ("ClothingBeltUtility", "belt"), ("OxygenTank", "suitstorage"), ("PassengerPDA", "id"),
        };
        var more = new List<EntityUid>();
        await Dress(others[0].Item1, others[0].Item2, rig =>
        {
            var lowest = Enumerable.Range(0, BodyRigCaps.Ordinary.Loops).Select(i => Dangle(rig, i, Math.Min(3 + i, 7))).ToList()[0];
            foreach (var slot in Enum.GetValues<BodyRigAnchorSlot>().Where(slot => BodyRigFit.IsItem(slot) && slot != BodyRigAnchorSlot.Hand))
            {
                // In places of their own, as those in one place share a mask.
                var anchor = new BodyRigAnchor { Slot = slot };
                anchor.X[East] = rig.Anchors.Count;
                (anchor.Orders[East], anchor.Beside[East]) = (BodyRigOrder.Under, lowest);
                rig.Anchors.Add(anchor);
            }
        });
        var client = _pair.Client;
        var inventory = client.System<InventorySystem>();
        void Equip(string prototype, string slot)
        {
            more.Add(client.EntMan.Spawn(prototype, MapCoordinates.Nullspace));
            Assert.That(inventory.TryEquip(_doll, more[^1], slot, silent: true, force: true), Is.True, $"{prototype} is worn.");
        }

        await client.WaitPost(() =>
        {
            foreach (var (prototype, slot) in others.Skip(1))
            {
                Equip(prototype, slot);
            }
        });
        var white = await White();
        var waited = 0;
        // Far too few for all that the hats ask for, and from before there is a weapon: with enough, none of them waits by then.
        await Make(2);
        try
        {
            await _pair.RunTicksSync(20);
            Assert.That(client.System<ClientBodyRigSystem>().TryGetWorn(_doll, out var variant), Is.True, "It is drawn.");
            Assert.That(variant!.Baked.Looped, Has.Count.EqualTo(BodyRigCaps.Ordinary.Loops), "All loops play.");
            await client.WaitPost(() => Equip("WeaponRifleAk", "back"));
            var mask = $"{WornKey("back")}-displacement";
            while (waited < 60 && Layer(mask).Texture == white)
            {
                await _pair.RunTicksSync(1);
                waited++;
            }
        }
        finally
        {
            await Make(4);
        }

        await client.WaitPost(() => more.ForEach(item => client.EntMan.DeleteEntity(item)));
        Assert.That(waited, Is.LessThanOrEqualTo(4), "It has its mask.");
    }

    private SpriteComponent.Layer Layer(string key)
    {
        var sprite = new Entity<SpriteComponent?>(_doll, _pair.Client.EntMan.GetComponent<SpriteComponent>(_doll));
        Assert.That(_pair.Client.System<SpriteSystem>().LayerMapTryGet(sprite, key, out var index, false), Is.True, $"There is no layer {key}.");
        return (SpriteComponent.Layer) sprite.Comp![index];
    }

    private bool HasLayer(string key)
    {
        var sprite = new Entity<SpriteComponent?>(_doll, _pair.Client.EntMan.GetComponent<SpriteComponent>(_doll));
        return _pair.Client.System<SpriteSystem>().LayerMapTryGet(sprite, key, out _, false);
    }

    [Test]
    public async Task PlainItemsHaveNoMore()
    {
        await Dress("ClothingBackpack", "back", rig => rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, X = new[] { 0, 0, 3, 0 } }));
        await _pair.Client.WaitAssertion(() =>
        {
            var layer = Layer("back-0");
            Assert.That(HasLayer("back-0-displacement"), Is.False, "Nothing is added to it.");
            Assert.That(layer.Shader, Is.Null, "It has no shader.");
            Assert.That(layer.Offset, Is.EqualTo(new Vector2(3, 0) / EyeManager.PixelsPerMeter), "It is where its anchor has it.");
            Assert.That(layer.Scale, Is.EqualTo(Vector2.One), "It is as large as it was.");
            Assert.That(layer.DirOffset, Is.EqualTo(SpriteComponent.DirectionOffset.None), "It shows the side it is seen from.");
        });
    }

    /// <summary>Two bags of other shapes end up in one box, a satchel where its kind has it, and each shows the side it is told to.</summary>
    [Test]
    [TestCase("ClothingBackpack", 6)]
    [TestCase("ClothingBackpackDuffel", 6)]
    [TestCase("ClothingBackpackSatchel", 12)]
    public async Task ItemsGoInTheirBox(string prototype, int bottom)
    {
        await Dress(prototype, "back", rig =>
        {
            foreach (var (kind, at) in new[] { (BodyRigItemKind.Any, 6), (BodyRigItemKind.Satchel, 12) })
            {
                var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Kind = kind };
                anchor.Boxes[East] = new BodyRigBox(0, 0, 32, at, BodyRigHold.Bottom);
                anchor.View[East] = 1;
                rig.Anchors.Add(anchor);
            }
        });
        await _pair.Client.WaitAssertion(() =>
        {
            var layer = Layer("back-0");
            var clicks = _pair.Client.ResolveDependency<Content.Client.Clickable.IClickMapManager>();
            var lowest = 0;
            for (var i = 0; i < 32 * 32; i++)
            {
                if (clicks.IsOpaque(layer.ActualRsi!, layer.State, Robust.Shared.Graphics.RSI.RsiDirection.South, 0, new Vector2i(i % 32, i / 32)))
                    lowest = i / 32 + 1;
            }

            Assert.That(lowest, Is.GreaterThan(0), "It shows from the front.");
            Assert.That(lowest - layer.Offset.Y * EyeManager.PixelsPerMeter, Is.EqualTo(bottom).Within(0.01f), "Its lowest pixel is on the bottom of the box.");
            Assert.That(layer.DirOffset, Is.EqualTo(SpriteComponent.DirectionOffset.Clockwise), "East shows its front.");
        });
    }

    /// <summary>In a pose that says so an item is out of the box it stands in, and back in it after.</summary>
    [Test]
    public async Task PosesTakeBoxesAway()
    {
        await Dress("ClothingBackpack", "back", rig =>
        {
            var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back };
            anchor.Boxes[East] = new BodyRigBox(0, 0, 8, 8, BodyRigHold.TopLeft);
            rig.Anchors.Add(anchor);
            var frame = new BodyRigFrame();
            frame.EnsureAnchor(BodyRigAnchorSlot.Back).Boxes[East] = BodyRigBox.NoBox;
            rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Out", Frames = { frame } });
        });
        var bodies = _pair.Client.System<ClientBodyRigSystem>();
        var boxed = Vector2.Zero;
        await _pair.Client.WaitAssertion(() =>
        {
            boxed = Layer("back-0").Offset;
            Assert.That(boxed, Is.Not.EqualTo(Vector2.Zero), "It is in its box.");
            bodies.ShowFrames(_doll, BodyRigTrigger.Pose, 0);
        });
        await _pair.RunTicksSync(10);
        await _pair.Client.WaitAssertion(() =>
        {
            Assert.That(Layer("back-0").Offset, Is.EqualTo(Vector2.Zero), "In the pose it is where a human has it.");
            bodies.Stand(_doll);
        });
        await _pair.RunTicksSync(10);
        await _pair.Client.WaitAssertion(() => Assert.That(Layer("back-0").Offset, Is.EqualTo(boxed), "It is in its box again."));
    }

    /// <summary>A pose that turns the trunk turns the bag on it, about the point it names.</summary>
    [Test]
    public async Task PosesTurnWhatIsWorn()
    {
        await Dress("ClothingBackpack", "back", rig =>
        {
            var torso = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso);
            var frame = new BodyRigFrame();
            var changed = frame.Ensure(torso);
            (changed.Turn[East], changed.PivotX[East], changed.PivotY[East], changed.Y[East]) = (90, rig.FrameX + 16, rig.FrameY + 26, 2);
            rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Bend", Frames = { frame } });
        });
        var bodies = _pair.Client.System<ClientBodyRigSystem>();
        await _pair.Client.WaitPost(() => bodies.ShowFrames(_doll, BodyRigTrigger.Pose, 0));
        await _pair.RunTicksSync(10);
        await _pair.Client.WaitAssertion(() =>
        {
            var layer = Layer("back-0");
            Assert.That(layer.Rotation.Degrees, Is.EqualTo(-90).Within(0.01), "It is turned.");
            // Its middle was ten pixels above the point.
            Assert.That((layer.Offset * EyeManager.PixelsPerMeter - new Vector2(10, -12)).Length(), Is.LessThan(0.01f), "It went around it, and down.");
            bodies.Stand(_doll);
        });
        await _pair.RunTicksSync(10);
        await _pair.Client.WaitAssertion(() => Assert.That((Layer("back-0").Offset, Layer("back-0").Rotation), Is.EqualTo((Vector2.Zero, Angle.Zero)), "It is back."));
    }

    /// <summary>
    /// A cloak is laid over the body in the facing that says so, wherever its art comes from, and is drawn as ever in others
    /// and in a pose that says so. What doesn't hang down the back isn't.
    /// </summary>
    [Test]
    [TestCase("ClothingNeckCloakGoliathCloak", true)]
    [TestCase("BedsheetWhite", true)]
    [TestCase("ClothingNeckScarfStripedRed", false)]
    public async Task CloaksAreDraped(string prototype, bool drapes)
    {
        await Dress(prototype, "neck", rig =>
        {
            var torso = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso);
            var tail = new BodyRigPart { Name = "Tail", Kind = BodyRigKind.Tail, Parent = torso, Pixels = new byte[BodyRigRules.SheetBytes(rig.Canvas)] };
            Array.Fill(tail.Depth, BodyRigDepth.Front);
            for (var i = 0; i < 12 * 3; i++)
            {
                tail.Pixels.AsSpan(BodyRigRules.PixelIndex(rig.Canvas, East, 15 + i % 12, 16 + i / 12), 4).Fill(255);
            }

            rig.Parts.Add(tail);
            var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Neck };
            anchor.Boxes[East] = new BodyRigBox(4, 8, 24, 20, BodyRigHold.Top, BodyRigStretch.Drape);
            rig.Anchors.Add(anchor);
            var frame = new BodyRigFrame();
            frame.EnsureAnchor(BodyRigAnchorSlot.Neck).Boxes[East] = BodyRigBox.NoBox;
            rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Plain", Frames = { frame } });
            var up = new BodyRigFrame();
            up.Ensure(torso).Y[East] = -2;
            rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Up", Frames = { up } });
        });
        var bodies = _pair.Client.System<ClientBodyRigSystem>();
        RSI draped = default!;
        await _pair.Client.WaitAssertion(() =>
        {
            draped = Layer("neck-0").ActualRsi!;
            Assert.That(draped.Path.ToString().StartsWith("/WGBodyRig/drape"), Is.EqualTo(drapes), $"It shows {draped.Path}.");
            if (drapes)
                Assert.That((Layer("neck-0").Offset, Layer("neck-0").Scale, Layer("neck-0").State.Name), Is.EqualTo((Vector2.Zero, Vector2.One, "drape")), "The picture is where the body is.");

            bodies.SetFacing(_doll, Direction.South);
        });
        if (!drapes)
            return;

        await _pair.RunTicksSync(5);
        await _pair.Client.WaitAssertion(() =>
        {
            Assert.That(Layer("neck-0").ActualRsi!.Path.ToString(), Does.StartWith("/Textures"), "From the front it is as drawn.");
            bodies.SetFacing(_doll, Direction.East);
        });
        await _pair.RunTicksSync(5);
        await _pair.Client.WaitAssertion(() =>
        {
            Assert.That(Layer("neck-0").ActualRsi, Is.SameAs(draped), "It is kept.");
            bodies.ShowFrames(_doll, BodyRigTrigger.Pose, 0);
        });
        await _pair.RunTicksSync(10);
        await _pair.Client.WaitAssertion(() =>
        {
            Assert.That(Layer("neck-0").ActualRsi!.Path.ToString(), Does.StartWith("/Textures"), "That pose has none of it.");
            bodies.ShowFrames(_doll, BodyRigTrigger.Pose, 0, 1);
        });
        await _pair.RunTicksSync(10);
        await _pair.Client.WaitAssertion(() =>
        {
            Assert.That(Layer("neck-0").ActualRsi!.Path.ToString(), Does.StartWith("/WGBodyRig/drape"), "It goes along with the trunk.");
            Assert.That(Layer("neck-0").ActualRsi, Is.Not.SameAs(draped), "In a picture of its own.");
            bodies.Stand(_doll);
        });
    }

    /// <summary>What only a later frame of a cloak's art shows is in its picture too.</summary>
    [Test]
    public async Task DrapedCloaksMove()
    {
        await Dress("BedsheetCult", "neck", rig =>
        {
            var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Neck };
            anchor.Boxes[East] = new BodyRigBox(4, 8, 24, 20, BodyRigHold.Top, BodyRigStretch.Drape);
            rig.Anchors.Add(anchor);
        });
        await _pair.Client.WaitAssertion(() =>
        {
            var picture = Layer("neck-0").ActualRsi!;
            Assert.That(picture.Path.ToString(), Does.StartWith("/WGBodyRig/drape"), "It is laid over the body.");
            Assert.That(picture.TryGetState("drape", out var state), Is.True, "It has its state.");
            var clicks = _pair.Client.ResolveDependency<Content.Client.Clickable.IClickMapManager>();
            HashSet<int> Shown(int frame) => Enumerable.Range(0, picture.Size.X * picture.Size.Y)
                .Where(i => clicks.IsOpaque(picture, "drape", Robust.Shared.Graphics.RSI.RsiDirection.East, frame, new Vector2i(i % picture.Size.X, i / picture.Size.X))).ToHashSet();
            var first = Shown(0);
            Assert.That(first, Is.Not.Empty, "It shows.");
            Assert.That(Enumerable.Range(1, state!.DelayCount - 1).Any(frame => !Shown(frame).IsSubsetOf(first)), Is.True, "A later frame has more.");
        });
    }

    /// <summary>A cloak whose own turn a pose undoes is drawn where its box is, and not in a picture that knows of neither.</summary>
    [Test]
    public async Task TurnedCloaksArentDraped()
    {
        await Dress("ClothingNeckCloakGoliathCloak", "neck", rig =>
        {
            var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Neck };
            anchor.Boxes[East] = new BodyRigBox(4, 8, 24, 20, BodyRigHold.Top, BodyRigStretch.Split);
            anchor.Turn[East] = 270;
            rig.Anchors.Add(anchor);
            var frame = new BodyRigFrame();
            var torso = frame.Ensure(rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso));
            (torso.Turn[East], torso.PivotX[East], torso.PivotY[East]) = (90, rig.FrameX + 16, rig.FrameY + 16);
            rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Upright", Frames = { frame } });
        });
        var bodies = _pair.Client.System<ClientBodyRigSystem>();
        await _pair.Client.WaitPost(() => bodies.ShowFrames(_doll, BodyRigTrigger.Pose, 0));
        await _pair.RunTicksSync(10);
        await _pair.Client.WaitAssertion(() =>
        {
            Assert.That(bodies.PoseOf(_doll), Is.Not.Null, "It is posed.");
            Assert.That(Layer("neck-0").ActualRsi!.Path.ToString(), Does.StartWith("/Textures"), "It shows its own art.");
            Assert.That(Math.Abs(Math.IEEERemainder(Layer("neck-0").Rotation.Degrees, 360)), Is.LessThan(0.01), "The turns make none.");
        });
    }

    /// <summary>Small tanks have a place of their own, and without one go where all in the slot does, not where large ones do.</summary>
    [Test]
    [TestCase("OxygenTank", 20)]
    [TestCase("EmergencyOxygenTank", 10)]
    [TestCase("DoubleEmergencyOxygenTank", 10)]
    [TestCase("NitrogenTank", 20)]
    public async Task SmallTanksAreTheirOwnKind(string prototype, int turn)
    {
        await Dress(prototype, "suitstorage", rig =>
        {
            foreach (var (kind, degrees) in new[] { (BodyRigItemKind.Any, 10), (BodyRigItemKind.Tank, 20) })
            {
                var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.SuitStorage, Kind = kind };
                Array.Fill(anchor.Turn, degrees);
                rig.Anchors.Add(anchor);
            }
        });
        await _pair.Client.WaitAssertion(() => Assert.That(Layer("suitstorage-0").Rotation.Degrees, Is.EqualTo(-turn).Within(0.01), "Its place."));
    }

    /// <summary>A tank with no picture of the side its place asks for shows the one it is seen from; others of its kind don't.</summary>
    [Test]
    [TestCase("OxygenTank", BodyRigItemKind.Tank, SpriteComponent.DirectionOffset.CounterClockwise)]
    [TestCase("EmergencyOxygenTank", BodyRigItemKind.SmallTank, SpriteComponent.DirectionOffset.None)]
    public async Task MissingSidesAreTheirOwn(string prototype, BodyRigItemKind kind, SpriteComponent.DirectionOffset offset)
    {
        await Dress(prototype, "suitstorage", rig =>
        {
            var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.SuitStorage, Kind = kind };
            anchor.View[East] = 2;
            anchor.Flips[East] = true;
            rig.Anchors.Add(anchor);
        });
        await _pair.Client.WaitAssertion(() =>
        {
            Assert.That(Layer("suitstorage-0").DirOffset, Is.EqualTo(offset), "The side it shows.");
            Assert.That(Layer("suitstorage-0").Scale.X < 0, Is.EqualTo(offset != SpriteComponent.DirectionOffset.None), "Only the side asked for is flipped.");
        });
    }

    /// <summary>A bag that goes under a part has a mask beside it, which changes with the pose and goes when the bag does.</summary>
    [Test]
    public async Task ItemsGoUnderParts()
    {
        await Dress("ClothingBackpack", "back", rig =>
        {
            var arm = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Arm && p.Side == BodyRigSide.Right);
            var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back };
            (anchor.Orders[East], anchor.Beside[East]) = (BodyRigOrder.Under, arm);
            rig.Anchors.Add(anchor);
            var frame = new BodyRigFrame();
            frame.EnsureAnchor(BodyRigAnchorSlot.Back).Orders[East] = BodyRigOrder.Top;
            rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Top", Frames = { frame } });
            // One that moves neither the bag nor what is over it.
            var head = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Head);
            var nod = new BodyRigFrame();
            nod.Ensure(head).X[East] = 1;
            rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Nod", Frames = { nod } });
        });
        var bodies = _pair.Client.System<ClientBodyRigSystem>();
        Texture? masked = null;
        await _pair.Client.WaitAssertion(() =>
        {
            Assert.That(Layer("back-0").ShaderPrototype?.Id, Is.EqualTo("WGBodyRigMask"), "It is drawn through its mask.");
            var mask = Layer("back-0-displacement");
            Assert.That(mask.CopyToShaderParameters?.LayerKey, Is.EqualTo("back-0"), "The mask is for it.");
            Assert.That(mask.Texture?.Size, Is.EqualTo(new Vector2i(32, 32)), "Something of it is hidden.");
            masked = mask.Texture;
            bodies.ShowFrames(_doll, BodyRigTrigger.Pose, 0);
        });
        await _pair.RunTicksSync(10);
        await _pair.Client.WaitAssertion(() =>
        {
            Assert.That(bodies.PoseOf(_doll)?.Index, Is.Zero, "It is in the pose.");
            Assert.That(Layer("back-0-displacement").Texture?.Size, Is.Not.EqualTo(new Vector2i(32, 32)), "In the pose nothing hides it.");
            bodies.ShowFrames(_doll, BodyRigTrigger.Pose, 0, 1);
        });
        await _pair.RunTicksSync(10);
        await _pair.Client.WaitAssertion(() =>
        {
            Assert.That(bodies.PoseOf(_doll)?.Number, Is.EqualTo(1), "It nods.");
            Assert.That(Layer("back-0-displacement").Texture, Is.SameAs(masked), "What hides it is as it was, and so is its mask.");
            Assert.That(_pair.Client.System<InventorySystem>().TryUnequip(_doll, "back", silent: true, force: true, reparent: false), Is.True, "It comes off.");
        });
        await _pair.RunTicksSync(5);
        await _pair.Client.WaitAssertion(() =>
        {
            Assert.That(HasLayer("back-0"), Is.False, "Its layer went.");
            Assert.That(HasLayer("back-0-displacement"), Is.False, "So did its mask.");
        });
    }

    /// <summary>A vest on a body that wears it from another side is drawn as a picture, one for each frame, on the layer it has.</summary>
    [Test]
    public async Task GarmentsAreWornFromAnotherSide()
    {
        var before = 0;
        await Dress("ClothingOuterArmorBasic", "outerClothing", rig =>
        {
            before = _pair.Client.EntMan.GetComponent<SpriteComponent>(_doll).AllLayers.Count();
            var torso = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso);
            rig.Parts[torso].Cloth.Set(1, East, 1, 1);
            var frame = new BodyRigFrame();
            frame.Ensure(torso).Y[East] = -2;
            rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Up", Frames = { frame } });
            var own = new BodyRigFrame();
            own.Ensure(torso).Cloth = new BodyRigClothSides();
            own.Ensure(torso).Cloth!.Set(1, East, East + 1, 0);
            rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Own", Frames = { own } });
        });
        var bodies = _pair.Client.System<ClientBodyRigSystem>();
        RSI standing = default!;
        await _pair.Client.WaitAssertion(() =>
        {
            var layer = Layer("outerClothing-0");
            standing = layer.ActualRsi!;
            Assert.That(standing.Path.ToString(), Does.StartWith("/WGBodyRig/picture"), "It is a picture.");
            Assert.That(layer.State.Name, Is.EqualTo("outerClothing"), "It is a picture.");
            Assert.That(HasLayer("outerClothing-0-displacement"), Is.True, "It keeps its map, which moves nothing.");
            bodies.ShowFrames(_doll, BodyRigTrigger.Pose, 0);
        });
        await _pair.RunTicksSync(10);
        await _pair.Client.WaitAssertion(() =>
        {
            var posed = Layer("outerClothing-0").ActualRsi!;
            Assert.That(bodies.PoseOf(_doll)!.Cloth.Pictures.Values.Select(made => made.Art), Does.Contain(posed), "The pose has a picture of it too.");
            Assert.That(posed, Is.Not.SameAs(standing), "Another one.");
            bodies.ShowFrames(_doll, BodyRigTrigger.Pose, 0, 1);
        });
        await _pair.RunTicksSync(10);
        await _pair.Client.WaitAssertion(() =>
        {
            Assert.That(Layer("outerClothing-0").ActualRsi!.Path.ToString(), Does.Contain("OuterClothing"), "Worn from its own side it is drawn with a map.");
            bodies.Stand(_doll);
        });
        await _pair.RunTicksSync(10);
        await _pair.Client.WaitAssertion(() => Assert.That(Layer("outerClothing-0").ActualRsi, Is.SameAs(standing), "It is kept."));
    }
}
