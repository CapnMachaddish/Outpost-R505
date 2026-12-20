using System.Linq;
using System.Numerics;
using Content.Client.Clickable;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Maths;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>Anatomy on custom bodies: where it is drawn, what hides it, and what is said of it.</summary>
[TestOf(typeof(BodyRigAnatomy))]
public sealed class BodyRigAnatomyTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private const string Penis = "wg-gen-under-penis";
    private const string PenisFront = "wg-gen-under-penis-front";
    private const string Vagina = "wg-gen-under-vagina";
    private const string Breasts = "wg-gen-under-breasts";

    private static readonly Vector2i Corner = new(4, 18);
    private static readonly Vector2i Extent = new(18, 7);

    private ClientBodyRigSystem _bodies = default!;
    private SpriteSystem _sprites = default!;
    private BodyRigData _rig = default!;
    private int _torso;
    private int _barrel;
    private int _leg;

    public override async Task Setup()
    {
        await base.Setup();
        _bodies = CEntMan.System<ClientBodyRigSystem>();
        _sprites = CEntMan.System<SpriteSystem>();
        await Client.WaitPost(() => _rig = _bodies.Template("Human", Sex.Male)!.Clone());

        // A taur: a barrel on the torso, and the legs on that.
        _torso = _rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Torso);
        _barrel = _rig.Parts.Count;
        _leg = _rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Leg);
        foreach (var part in _rig.Parts.Where(part => part.Kind == BodyRigKind.Leg))
        {
            part.Parent = _barrel;
        }

        var barrel = new BodyRigPart { Name = "Barrel", Kind = BodyRigKind.Segment, Parent = _torso, Pixels = Block(Corner, Extent) };
        _rig.Parts.ForEach(part => Array.Fill(part.Order, part.Order[0] + 1));
        _rig.Parts.Add(barrel);
        // From behind it is the barrel that is seen.
        barrel.Order[1] = 30;
        await AddGravity();
        await GenitalConsentTestHelpers.SetPlayerConsent(Pair, GenitalTestHelpers.MasterToggle);
        await Server.WaitPost(() =>
        {
            SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer).Age = 30;
            GenitalTestHelpers.SetMirror(SEntMan, SPlayer,
                penis: new GenitalOrganState { Shape = GenitalTestHelpers.PenisHuman, Step = 3, Color = Color.Red },
                vagina: new GenitalOrganState { Shape = GenitalTestHelpers.VaginaHuman, Step = 1, Color = Color.Blue },
                breasts: new GenitalOrganState { Shape = GenitalTestHelpers.BreastsPair, Step = 3, Color = Color.Lime });
        });
        await RunTicks(5);
    }

    private static byte[] Block(Vector2i corner, Vector2i size)
    {
        var sheet = new byte[BodyRigRules.SheetBytes(BodyRigRules.FrameSize)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < size.X * size.Y; i++)
            {
                sheet.AsSpan(BodyRigRules.PixelIndex(BodyRigRules.FrameSize, f, corner.X + i % size.X, corner.Y + i / size.X), 4).Fill(255);
            }
        }

        return sheet;
    }

    private async Task Wear()
    {
        var rig = _rig.Clone();
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null);
        var hash = ServerBodyRigSystem.Hash(rig);
        await Client.WaitPost(() => _bodies.Remember(hash, rig));
        await Server.WaitPost(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.BodyRig = hash;
            SEntMan.Dirty(SPlayer, humanoid);
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(SPlayer, hash, rig);
        });
        await RunTicks(20);
        await Client.WaitAssertion(() => Assert.That(_bodies.TryGetWorn(CPlayer, out var variant) && variant.Key == hash, Is.True));
    }

    private SpriteComponent.Layer Find(string key)
    {
        var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
        return _sprites.LayerMapTryGet((CPlayer, sprite), key, out var index, false) ? (SpriteComponent.Layer) sprite[index] : null;
    }

    /// <summary>The pixels a layer draws in a facing, on a canvas the size of the body's.</summary>
    private Vector2i[] Drawn(string key, int facing)
    {
        if (Find(key) is not { Visible: true, ActualRsi: { } rsi } layer)
            return Array.Empty<Vector2i>();

        Assert.That(rsi.Size, Is.EqualTo(new Vector2i(BodyRigRules.FrameSize, BodyRigRules.FrameSize)));
        var clicks = Client.ResolveDependency<IClickMapManager>();
        return Enumerable.Range(0, rsi.Size.X * rsi.Size.Y)
            .Select(i => new Vector2i(i % rsi.Size.X, i / rsi.Size.X))
            .Where(at => clicks.IsOpaque(rsi, layer.State, (RsiDirection) facing, 0, at))
            .ToArray();
    }

    /// <summary>Gives the body an anchor for anatomy, where it would go without one.</summary>
    private BodyRigAnchor Anchor(BodyRigAnchorSlot slot)
    {
        var anchor = BodyRigAnatomy.Default(_rig, slot);
        _rig.Anchors.Add(anchor);
        return anchor;
    }

    private static bool OnBarrel(Vector2i at)
    {
        return at.X >= Corner.X && at.Y >= Corner.Y && at.X < Corner.X + Extent.X && at.Y < Corner.Y + Extent.Y;
    }

    /// <summary>Anatomy goes on a body nobody placed it on: on the torso, under the barrel or at the rear.</summary>
    [Test]
    public async Task GoesWhereTheBodySuggests()
    {
        await Wear();
        await Client.WaitAssertion(() =>
        {
            Assert.That(BodyRigPose.Carrier(_rig, BodyRigAnchorSlot.Penis, -1), Is.EqualTo(_barrel));
            Assert.That(Drawn(Breasts, 0), Is.Not.Empty);
            Assert.That(Find(Breasts).Color, Is.EqualTo(Color.Lime));
            Assert.That(Drawn(Penis, 0), Is.Empty, "The barrel hides it from the front.");
            Assert.That(Drawn(Penis, 1), Is.Empty);
            Assert.That(Drawn(Penis, 2), Is.Not.Empty);
            Assert.That(Drawn(Penis, 2).Average(at => at.X), Is.LessThan(Corner.X + Extent.X / 2f), "Facing east the rear is west.");
            Assert.That(Drawn(Penis, 3).Average(at => at.X), Is.GreaterThan(Drawn(Penis, 2).Average(at => at.X)));
            Assert.That(Drawn(Vagina, 1), Is.Not.Empty, "It shows from behind.");
            Assert.That(Drawn(Vagina, 0), Is.Empty);
            Assert.That(Find(PenisFront), Is.Null);
        });

        // On a body that is no taur it is where a human has it.
        _rig.Parts.RemoveAt(_barrel);
        foreach (var part in _rig.Parts.Where(part => part.Parent == _barrel))
        {
            part.Parent = _torso;
        }

        await Wear();
        await Client.WaitAssertion(() =>
        {
            Assert.That(Drawn(Penis, 0), Does.Contain(new Vector2i(15, 22)));
            Assert.That(Drawn(Penis, 1), Is.Empty);
        });

        // And it is as it was once the body comes off.
        await Server.WaitPost(() => SEntMan.System<ServerBodyRigSystem>().TakeOff((SPlayer, SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer))));
        await RunTicks(20);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Find(Penis).Visible, Is.True);
            Assert.That(Find(Penis).State.Name, Is.EqualTo("penis_human_3_0_FRONT"));
            Assert.That(Find(Penis).Offset, Is.EqualTo(Vector2.Zero));
        });
    }

    /// <summary>The player's own placement: moved, seen from another side, flipped, turned and drawn under parts.</summary>
    [Test]
    public async Task GoesWhereThePlayerPutsIt()
    {
        var anchor = Anchor(BodyRigAnchorSlot.Penis);
        Array.Clear(anchor.X);
        Array.Clear(anchor.Y);
        Array.Clear(anchor.Hides);
        anchor.Draw = BodyRigDraw.Top;
        anchor.View[0] = 3;
        anchor.View[1] = 1;
        anchor.X[1] = 5;
        anchor.Flips[2] = true;
        anchor.Turn[3] = 180;
        await Wear();
        Vector2i[] east = null;
        await Client.WaitAssertion(() =>
        {
            east = Drawn(Penis, 0);
            Assert.That(east, Does.Contain(new Vector2i(17, 22)).And.Not.Contain(new Vector2i(14, 22)), "Seen from the side while it faces south.");
            Assert.That(Drawn(Penis, 1), Does.Contain(new Vector2i(15 + 5, 22)));
            Assert.That(Drawn(Penis, 2), Is.EquivalentTo(east.Select(at => new Vector2i(31 - at.X, at.Y))));
            Assert.That(Drawn(Penis, 3), Is.Not.Empty);
            Assert.That(Drawn(Penis, 3).Max(at => at.Y), Is.LessThan(16), "It is upside down.");
        });

        // The leg is drawn over the barrel, so it hides what is in front of that only.
        _rig.Parts[_leg].Pixels = Block(new Vector2i(0, 24), new Vector2i(32, 8));
        anchor.Draw = BodyRigDraw.Over;
        foreach (var part in _rig.Parts.Where((_, i) => i != _leg && i != _barrel))
        {
            Array.Fill(part.Order, 0);
        }

        Array.Fill(_rig.Parts[_barrel].Order, 1);
        Array.Fill(_rig.Parts[_leg].Order, 2);

        await Wear();
        await Client.WaitAssertion(() =>
        {
            Assert.That(east.Where(at => at.Y >= 24), Is.Not.Empty);
            Assert.That(Drawn(Penis, 0), Is.EquivalentTo(east.Where(at => at.Y < 24)));
        });

        // Behind the barrel, only what reaches past it and the leg is left.
        anchor.Draw = BodyRigDraw.Under;
        _rig.Parts[_leg].Pixels = Block(new Vector2i(0, 30), new Vector2i(32, 2));
        await Wear();
        await Client.WaitAssertion(() => Assert.That(Drawn(Penis, 0), Is.EquivalentTo(east.Where(at => !OnBarrel(at)))));

        // Where its part is drawn over clothing, so is it.
        anchor.Draw = BodyRigDraw.Top;
        _rig.Parts[_barrel].Depth[0] = BodyRigDepth.Front;
        await Wear();
        await Client.WaitAssertion(() =>
        {
            Assert.That(Drawn(Penis, 0), Is.Empty);
            Assert.That(Drawn(PenisFront, 0), Is.EquivalentTo(east));
            Assert.That(Find(PenisFront).Color, Is.EqualTo(Color.Red));
            Assert.That(Drawn(Penis, 1), Is.Not.Empty);
            Assert.That(Drawn(PenisFront, 1), Is.Empty);
        });

        // Nothing of it stays once it isn't shown.
        await Server.WaitPost(() => GenitalTestHelpers.SetMirror(SEntMan, SPlayer));
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Find(PenisFront), Is.Null);
            Assert.That(Find(Penis).Visible, Is.False);
        });
    }

    /// <summary>Poses and loops carry it along, and a frame does more to it.</summary>
    [Test]
    public async Task MovesInFrames()
    {
        Anchor(BodyRigAnchorSlot.Penis).Draw = BodyRigDraw.Top;
        var rear = new BodyRigFrame { Time = 100 };
        rear.Parts.Add(new BodyRigFramePart { Part = _barrel, X = new[] { 0, 0, 2, 0 }, Y = new[] { 0, 0, -3, 0 } });
        rear.EnsureAnchor(BodyRigAnchorSlot.Penis).X[2] = 1;
        var hide = new BodyRigFrame { Time = 100 };
        hide.EnsureAnchor(BodyRigAnchorSlot.Penis).Hidden = true;
        _rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Rear", Frames = { rear } });
        _rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Hide", Frames = { hide } });
        await Wear();
        Vector2i[] standing = null;
        Vector2i[] breasts = null;
        await Client.WaitAssertion(() =>
        {
            standing = Drawn(Penis, 2);
            breasts = Drawn(Breasts, 0);
            Assert.That(standing, Is.Not.Empty);
            Assert.That(breasts, Is.Not.Empty);
        });
        await Pose(0);
        await Client.WaitAssertion(() => Assert.That(Drawn(Penis, 2), Is.EquivalentTo(standing.Select(at => at + new Vector2i(3, -3)))));
        await Pose(1);
        await Client.WaitAssertion(() => Assert.That(Drawn(Penis, 2), Is.Empty));
        await Client.WaitPost(() => _bodies.Stand(CPlayer));
        await RunTicks(10);
        await Client.WaitAssertion(() => Assert.That(Drawn(Penis, 2), Is.EquivalentTo(standing)));

        // The breasts are on the torso, which a loop of the barrel leaves alone.
        _rig.Animations.Clear();
        foreach (var part in _rig.Parts.Where((part, i) => i == _leg || part.Parent == _leg))
        {
            part.WearAll(BodyRigWear.None);
        }

        var sway = new BodyRigFrame { Time = 100 };
        sway.Parts.Add(new BodyRigFramePart { Part = _leg, X = new[] { 0, 0, 4, 0 } });
        sway.EnsureAnchor(BodyRigAnchorSlot.Breasts).X[2] = 9;
        _rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Loop, Name = "Sway", Part = _leg, Frames = { sway } });
        _rig.Anchors.Find(anchor => anchor.Slot == BodyRigAnchorSlot.Penis).Part = _leg;
        await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Loop, 0));
        await Wear();
        await Client.WaitAssertion(() =>
        {
            Assert.That(Drawn(Penis, 2), Is.EquivalentTo(standing.Select(at => at + new Vector2i(4, 0))));
            Assert.That(Drawn(Breasts, 0), Is.EquivalentTo(breasts));
        });

        async Task Pose(int number)
        {
            await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Pose, 0, number));
            await RunTicks(10);
            await Client.WaitAssertion(() => Assert.That(_bodies.PoseOf(CPlayer), Is.Not.Null));
        }
    }

    /// <summary>Anatomy goes unseen and unmentioned with the part it is on, and comes back with it.</summary>
    [Test]
    public async Task GoesWithItsPart()
    {
        await Wear();
        var coverage = SEntMan.System<GenitalCoverageSystem>();
        var bodies = SEntMan.System<SharedBodySystem>();
        var genitals = SEntMan.GetComponent<GenitalsComponent>(SPlayer);
        EntityUid barrel = default;
        EntityUid on = default;
        var slot = "";
        await Server.WaitAssertion(() =>
        {
            Assert.That(genitals.Lost, Is.EqualTo(GenitalSlotFlags.None));
            barrel = SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer).Shows[_barrel];
            (on, slot) = bodies.GetParentPartAndSlotOrNull(barrel)!.Value;
            Assert.That(bodies.DetachPart(on, slot, barrel), Is.True);
            Assert.That(genitals.Lost, Is.EqualTo(GenitalSlotFlags.Penis | GenitalSlotFlags.Testicles | GenitalSlotFlags.Vagina));
            Assert.That(Exposure(GenitalSlot.Penis).Present, Is.False);
            Assert.That(Exposure(GenitalSlot.Breasts).Exposed, Is.True);
        });
        await RunTicks(20);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Drawn(Penis, 2), Is.Empty);
            Assert.That(Drawn(Breasts, 0), Is.Not.Empty);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(bodies.AttachPart(on, slot, barrel), Is.True);
            Assert.That(genitals.Lost, Is.EqualTo(GenitalSlotFlags.None));
            Assert.That(Exposure(GenitalSlot.Penis).Exposed, Is.True);
        });
        await RunTicks(20);
        await Client.WaitAssertion(() => Assert.That(Drawn(Penis, 2), Is.Not.Empty));

        // Without the body it can't be lost.
        await Server.WaitAssertion(() =>
        {
            bodies.DetachPart(on, slot, barrel);
            SEntMan.System<ServerBodyRigSystem>().TakeOff((SPlayer, SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer)));
            Assert.That(genitals.Lost, Is.EqualTo(GenitalSlotFlags.None));
        });

        GenitalExposure Exposure(GenitalSlot organ)
        {
            return coverage.GetExposure((SPlayer, genitals), organ, coverage.GetCoverage((SPlayer, genitals, null)));
        }
    }

    /// <summary>A taur can move its bottoms to the hindquarters without refitting its uniform.</summary>
    [Test]
    public async Task ManualBottomsOnBarrel()
    {
        Assert.That(BodyRigRules.GarmentPart(_rig, BodyRigAnchorSlot.Bottoms), Is.EqualTo(_barrel));
        var fit = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Bottoms, Part = _barrel, Scale = 150 };
        Array.Fill(fit.X, 4);
        _rig.Anchors.Add(fit);
        await Server.WaitPost(() =>
        {
            var body = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            body.BodyRigUnderwear = true;
            body.MarkingSet.AddBack(MarkingCategories.UndergarmentBottom, new Marking("UndergarmentBottomBoxers", 1));
        });
        await Wear();
        await Client.WaitAssertion(() =>
        {
            const string key = "UndergarmentBottomBoxers-boxers";
            var layer = Find(key);
            Assert.That(layer, Is.Not.Null);
            Assert.That(layer.Visible, Is.True);
            Assert.That(layer.Scale.X, Is.EqualTo(1.5f));
            Assert.That(layer.Offset.X, Is.EqualTo(4f / 32));
            Assert.That(Find($"{key}-displacement"), Is.Null);
        });
    }

    /// <summary>Underwear covers a custom body only when its player has it drawn there.</summary>
    [Test]
    public async Task UndrawnUnderwearCoversNothing()
    {
        await Server.WaitAssertion(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.MarkingSet.AddBack(MarkingCategories.UndergarmentBottom, new Marking("UndergarmentBottomBoxers", 1));
            Assert.That(GenitalCoverageSystem.HasVisibleUndergarment(humanoid, UndergarmentSlot.Bottom), Is.True);
        });
        await Wear();
        await Server.WaitAssertion(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            Assert.That(GenitalCoverageSystem.HasVisibleUndergarment(humanoid, UndergarmentSlot.Bottom), Is.False);
            humanoid.BodyRigUnderwear = true;
            Assert.That(GenitalCoverageSystem.HasVisibleUndergarment(humanoid, UndergarmentSlot.Bottom), Is.True);
        });
    }

    /// <summary>A flipped item is mirrored about its own middle and turned after.</summary>
    [Test]
    public async Task ItemsAreFlipped()
    {
        const string hair = "wg-test-hair";
        _rig.Anchors.RemoveAll(anchor => anchor.Slot == BodyRigAnchorSlot.Hair);
        var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hair };
        Array.Fill(anchor.Flips, true);
        Array.Fill(anchor.Turn, 90);
        _rig.Anchors.Add(anchor);
        await Wear();
        await Client.WaitAssertion(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            const int index = 0;
            _sprites.AddBlankLayer((CPlayer, sprite), index);
            _sprites.LayerMapSet((CPlayer, sprite), hair, index);
            _sprites.LayerSetOffset((CPlayer, sprite), index, new Vector2(1, 0));
            Assert.That(_bodies.AnchorLayer(CPlayer, hair, BodyRigAnchorSlot.Hair), Is.True);
            var layer = Find(hair);
            Assert.That(layer.Scale, Is.EqualTo(new Vector2(-1, 1)));
            // What is to the right goes to the left, and that up.
            Assert.That((layer.Offset - new Vector2(0, 1)).Length(), Is.LessThan(0.01f));
        });
    }
}
