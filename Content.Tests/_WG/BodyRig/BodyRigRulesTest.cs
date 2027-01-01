using System;
using Content.Shared._WG.BodyRig;
using Color = Robust.Shared.Maths.Color;
using NUnit.Framework;

namespace Content.Tests._WG.BodyRig;

/// <summary>Validation, the stored encoding and the distance transform.</summary>
[TestFixture]
[TestOf(typeof(BodyRigRules))]
public sealed class BodyRigRulesTest
{
    /// <summary>A small valid body: a torso block and a head block, each drawn in every facing.</summary>
    private static BodyRigData Simple(int canvas = BodyRigRules.FrameSize)
    {
        var rig = new BodyRigData { Canvas = canvas };
        rig.Parts.Add(Block("torso", BodyRigKind.Torso, -1, canvas, 10, 14, 12, 10));
        rig.Parts.Add(Block("head", BodyRigKind.Head, 0, canvas, 12, 6, 8, 8));
        return rig;
    }

    private static BodyRigPart Block(string name, BodyRigKind kind, int parent, int canvas, int x0, int y0, int w, int h)
    {
        var part = new BodyRigPart
        {
            Name = name,
            Kind = kind,
            Parent = parent,
            Pixels = new byte[BodyRigRules.SheetBytes(canvas)],
        };

        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var y = y0; y < y0 + h; y++)
            {
                for (var x = x0; x < x0 + w; x++)
                {
                    var o = BodyRigRules.PixelIndex(canvas, f, x, y);
                    part.Pixels[o] = (byte) (x * 7);
                    part.Pixels[o + 1] = (byte) (y * 5);
                    part.Pixels[o + 2] = (byte) f;
                    part.Pixels[o + 3] = 255;
                }
            }
        }

        return part;
    }

    private static string Check(BodyRigData rig)
    {
        return BodyRigRules.Validate(rig, BodyRigRules.Limits.Default);
    }

    /// <summary>One manual override per garment, tied to a valid part across saves.</summary>
    [TestCase(BodyRigAnchorSlot.Undershirt)]
    [TestCase(BodyRigAnchorSlot.Bottoms)]
    [TestCase(BodyRigAnchorSlot.Socks)]
    public void GarmentCarrier(BodyRigAnchorSlot slot)
    {
        var rig = Simple(64);
        rig.Parts.Add(Block("tail", BodyRigKind.Tail, 0, rig.Canvas, 21, 22, 8, 3));
        var fit = new BodyRigAnchor { Slot = slot, Part = 2, Scale = 125, Turn = { [2] = 90 }, Flips = { [3] = true } };
        rig.Anchors.Add(fit);
        Assert.That(Check(rig), Is.Null);
        var saved = BodyRigCodec.Decode(BodyRigCodec.Encode(rig, true), BodyRigTestPixels.Read)!;
        Assert.That(BodyRigPose.Carrier(saved, slot, -1), Is.EqualTo(2));
        Assert.That(saved.GetAnchor(slot)?.Scale, Is.EqualTo(125));
        Assert.That(saved.GetAnchor(slot)?.Turn[2], Is.EqualTo(90));
        Assert.That(saved.GetAnchor(slot)?.Flips[3], Is.True);
        rig.Anchors.Add(new BodyRigAnchor { Slot = slot, Part = 0 });
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-invalid"));
        rig.Anchors.RemoveAt(1);
        fit.Part = rig.Parts.Count;
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-invalid"));
    }

    /// <summary>The torso and the head go on nothing that is worth cutting off.</summary>
    [TestCase(BodyRigKind.None, BodyRigAbility.None, true)]
    [TestCase(BodyRigKind.Segment, BodyRigAbility.None, true)]
    [TestCase(BodyRigKind.Segment, BodyRigAbility.Holds, false)]
    [TestCase(BodyRigKind.Segment, BodyRigAbility.Moves, false)]
    [TestCase(BodyRigKind.Arm, BodyRigAbility.None, false)]
    [TestCase(BodyRigKind.Leg, BodyRigAbility.None, false)]
    [TestCase(BodyRigKind.Tail, BodyRigAbility.None, false)]
    public void CoreIsOnNothingWorthCuttingOff(BodyRigKind kind, BodyRigAbility abilities, bool valid)
    {
        for (var core = 0; core < 2; core++)
        {
            var rig = Simple();
            rig.Parts.Add(Block("under", kind, core == 0 ? -1 : 0, rig.Canvas, 0, 0, 1, 1));
            rig.Parts[2].Abilities = abilities;
            rig.Parts[core].Parent = 2;
            var error = BodyRigRules.Validate(rig, BodyRigRules.Limits.Default, out var fault);
            Assert.That(error, valid ? Is.Null : Is.EqualTo("wg-body-rig-error-core"));
            Assert.That(fault, Is.EqualTo(valid ? -1 : 2));

            // One that was saved is still worn.
            Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Widest), Is.Null);
        }

        var headless = Simple();
        headless.Parts[1].Parent = -1;
        headless.Parts[0].Parent = 1;
        Assert.That(Check(headless), Is.EqualTo("wg-body-rig-error-core"), "The head isn't kept on by the torso.");
    }

    /// <summary>Every limb has a number to be aimed at by.</summary>
    [TestCase(BodyRigKind.Arm, BodyRigSide.Left, 4)]
    [TestCase(BodyRigKind.Foot, BodyRigSide.Right, 4)]
    [TestCase(BodyRigKind.Arm, BodyRigSide.Middle, 8)]
    [TestCase(BodyRigKind.Tail, BodyRigSide.Middle, 4)]
    [TestCase(BodyRigKind.None, BodyRigSide.Middle, 20)]
    public void ZonesHoldFourLimbs(BodyRigKind kind, BodyRigSide side, int most)
    {
        var rig = Simple();
        for (var i = 0; i < most; i++)
        {
            rig.Parts.Add(Block($"limb {i}", kind, 0, rig.Canvas, 0, 0, 1, 1));
            rig.Parts[^1].Side = side;
        }

        Assert.That(Check(rig), Is.Null);
        if (kind == BodyRigKind.None)
            return;

        // Segments are in the zone of the tails.
        rig.Parts.Add(Block("more", kind == BodyRigKind.Tail ? BodyRigKind.Segment : kind, 0, rig.Canvas, 0, 0, 1, 1));
        rig.Parts[^1].Side = side;
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-crowded"));
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Widest), Is.Null, "One that was saved is still worn.");
    }

    [Test]
    public void SimpleBodyIsValid()
    {
        Assert.That(Check(Simple()), Is.Null);
    }

    [Test]
    public void RejectsBadBodies()
    {
        var rig = Simple();
        rig.Canvas = 48;
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-canvas"));

        rig = Simple(BodyRigRules.MaxCanvas);
        rig.FrameX = 40;
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-frame"));

        rig = Simple();
        rig.Parts[0].Kind = BodyRigKind.None;
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-torso"));

        rig = Simple();
        rig.Parts.Add(rig.Parts[1].Clone());
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-head"));

        rig = Simple();
        rig.Parts[0].Mount = "not an id";
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-invalid"));

        rig = Simple();
        rig.Parts[0].Mount = "A";
        rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Mount, Part = 0 });
        Assert.That(Check(rig), Is.Null);
        Assert.That(BodyRigCodec.Encode(BodyRigCodec.Decode(BodyRigCodec.Encode(rig, true), BodyRigTestPixels.Read)!, false),
            Is.EqualTo(BodyRigCodec.Encode(rig, false)));
        rig.Anchors[0].Part = 1;
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-invalid"), "The part has no mount.");

        rig = Simple();
        rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hair, X = new[] { int.MinValue, 0, 0, 0 } });
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-anchor"));

        // A body never passes for a part, which needn't show enough to be worn.
        var loose = BodyRigRules.Limits.Default with { Loose = true };
        rig = Simple();
        Assert.That(BodyRigRules.Validate(rig, loose), Is.EqualTo("wg-body-rig-error-torso-part"));
        rig.Parts[0].Kind = BodyRigKind.None;
        Assert.That(BodyRigRules.Validate(rig, loose), Is.Null);

        rig = Simple();
        for (var i = 0; i < 3; i++)
        {
            var part = Block($"horn {i}", BodyRigKind.None, 0, rig.Canvas, 0, 0, 1, 1);
            part.Mount = "A";
            rig.Parts.Add(part);
        }

        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-mounts"));

        rig = Simple();
        rig.Parts[0].Parent = 1;
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-loop"));

        rig = Simple();
        for (var i = 0; i < 5; i++)
        {
            rig.Parts.Add(Block($"hand {i}", BodyRigKind.Hand, 0, rig.Canvas, 0, 0, 1, 1));
        }

        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-holders"));

        // Holding counts whatever the kind: four hands and a tail that holds are five holders.
        rig = Simple();
        for (var i = 0; i < 4; i++)
        {
            rig.Parts.Add(Block($"hand {i}", BodyRigKind.Hand, 0, rig.Canvas, 0, 0, 1, 1));
        }

        Assert.That(Check(rig), Is.Null);
        var tail = Block("tail", BodyRigKind.Tail, 0, rig.Canvas, 0, 0, 1, 1);
        tail.Abilities = BodyRigAbility.Holds;
        rig.Parts.Add(tail);
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-holders"));

        rig = Simple();
        for (var i = 0; i < 4; i++)
        {
            rig.Parts.Add(Block($"leg {i}", BodyRigKind.Leg, 0, rig.Canvas, 0, 0, 1, 1));
        }

        Assert.That(Check(rig), Is.Null);
        var arm = Block("arm", BodyRigKind.Arm, 0, rig.Canvas, 0, 0, 1, 1);
        arm.Abilities = BodyRigAbility.Moves;
        rig.Parts.Add(arm);
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-movers"));

        // A pocket takes the place of a part that holds items, and nothing in it is placed.
        rig = Simple();
        for (var i = 0; i < 3; i++)
        {
            rig.Parts.Add(Block($"hand {i}", BodyRigKind.Hand, 0, rig.Canvas, 0, 0, 1, 1));
        }

        rig.Parts.Add(Block("tail", BodyRigKind.Tail, 0, rig.Canvas, 0, 0, 1, 1));
        rig.Parts[^1].Mount = BodyRigRules.PocketMount;
        Assert.That(Check(rig), Is.Null);
        Assert.That(BodyRigRules.Cost(rig, new BodyRigCosts(5, 0, 0, 0, 0)), Is.EqualTo(10));
        rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Mount, Part = rig.Parts.Count - 1 });
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-invalid"));
        rig.Anchors.Clear();
        rig.Parts.Add(Block("hand", BodyRigKind.Hand, 0, rig.Canvas, 0, 0, 1, 1));
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-holders"));

        // A segment may be given abilities as limbs are, and there are only so many.
        rig = Simple();
        for (var i = 0; i < BodyRigRules.MaxSegments; i++)
        {
            rig.Parts.Add(Block($"segment {i}", BodyRigKind.Segment, 0, rig.Canvas, 0, 0, 1, 1));
        }

        rig.Parts[2].Abilities = BodyRigAbility.Moves | BodyRigAbility.Holds;
        Assert.That(Check(rig), Is.Null);
        rig.Parts.Add(Block("segment", BodyRigKind.Segment, 0, rig.Canvas, 0, 0, 1, 1));
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-segments"));

        rig = Simple();
        rig.Parts[0].Abilities = BodyRigAbility.Holds;
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-abilities"));

        // A pixel that can hardly be seen isn't shown.
        rig = Simple();
        foreach (var part in rig.Parts)
        {
            for (var i = 3; i < part.Pixels.Length; i += 4)
            {
                part.Pixels[i] = Math.Min(part.Pixels[i], (byte) (BodyRigRules.SolidAlpha - 1));
            }
        }

        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-small"));

        rig = Simple();
        rig.Parts.Add(Block("bow", BodyRigKind.None, 0, rig.Canvas, 0, 0, 1, 1));
        rig.Parts[2].Abilities = BodyRigAbility.Moves;
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-abilities"));

        rig = Simple();
        rig.Parts.Add(Block("tail", BodyRigKind.Tail, 0, rig.Canvas, 0, 0, 1, 1));
        rig.Parts[2].Abilities = (BodyRigAbility) 8;
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-invalid"));

        rig = Simple();
        rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, X = { [0] = 40 } });
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-anchor"));

        rig = Simple();
        rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand, Part = 1 });
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-invalid"));

        // A held item sits on anything that holds, not only on hands.
        rig = Simple();
        rig.Parts.Add(Block("tail", BodyRigKind.Tail, 0, rig.Canvas, 0, 0, 1, 1));
        rig.Parts[2].Abilities = BodyRigAbility.Holds;
        rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand, Part = 2 });
        Assert.That(Check(rig), Is.Null);

        rig = Simple();
        rig.Parts[0].Pixels = new byte[3];
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-invalid"));

        rig = new BodyRigData();
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-parts"));

        rig = Simple();
        rig.Parts[0] = Block("torso", BodyRigKind.Torso, -1, rig.Canvas, 0, 0, 3, 3);
        rig.Parts[1] = Block("head", BodyRigKind.Head, 0, rig.Canvas, 5, 5, 3, 3);
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-small"));
    }

    /// <summary>A body whose art is nearly all on what can be cut off would be unseen without it.</summary>
    [TestCase(BodyRigKind.Arm, false)]
    [TestCase(BodyRigKind.Tail, false)]
    [TestCase(BodyRigKind.Segment, false)]
    [TestCase(BodyRigKind.None, true)]
    public void CoreIsSeen(BodyRigKind kind, bool valid)
    {
        var rig = Simple();
        rig.Parts[0] = Block("torso", BodyRigKind.Torso, -1, rig.Canvas, 12, 14, 3, 3);
        rig.Parts[1] = Block("head", BodyRigKind.Head, 0, rig.Canvas, 12, 6, 3, 3);
        rig.Parts.Add(Block("rest", kind, 0, rig.Canvas, 8, 16, 14, 12));
        Assert.That(Check(rig), valid ? Is.Null : Is.EqualTo("wg-body-rig-error-small-core"));
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Widest), Is.Null, "One that was saved is still worn.");

        // What hangs from a limb goes with it.
        rig.Parts.Add(Block("cloak", BodyRigKind.None, 2, rig.Canvas, 8, 2, 14, 12));
        Assert.That(Check(rig), valid ? Is.Null : Is.EqualTo("wg-body-rig-error-small-core"));
        rig.Parts[3].Parent = 0;
        Assert.That(Check(rig), Is.Null);

        // The torso is kept on by the segment, which then stays too.
        if (kind != BodyRigKind.Segment)
            return;

        rig.Parts.RemoveAt(3);
        rig.Parts[2].Parent = -1;
        rig.Parts[0].Parent = 2;
        Assert.That(Check(rig), Is.Null);
    }

    /// <summary>Anchors listed in another order are the same body.</summary>
    [Test]
    public void AnchorOrderIsNothing()
    {
        BodyRigData Anchored(params BodyRigAnchorSlot[] slots)
        {
            var rig = Simple();
            foreach (var slot in slots)
            {
                rig.Anchors.Add(new BodyRigAnchor { Slot = slot, X = { [0] = (int) slot } });
            }

            Assert.That(Check(rig), Is.Null);
            return rig;
        }

        var one = Anchored(BodyRigAnchorSlot.Back, BodyRigAnchorSlot.Hair, BodyRigAnchorSlot.Mask);
        var other = Anchored(BodyRigAnchorSlot.Mask, BodyRigAnchorSlot.Back, BodyRigAnchorSlot.Hair);
        Assert.That(BodyRigCodec.Encode(one, false), Is.EqualTo(BodyRigCodec.Encode(other, false)));
    }

    /// <summary>Only a PNG is decoded: another format's header could say any size.</summary>
    [Test]
    public void SheetsArePngs()
    {
        var png = BodyRigCodec.ToPng(Simple().Parts[0].Pixels, BodyRigRules.FrameSize);
        var side = BodyRigRules.FrameSize * 2;
        Assert.That(BodyRigCodec.HasSize(png, side, side), Is.True);
        Assert.That(BodyRigCodec.HasSize(png, side, side * 2), Is.False);
        Assert.That(BodyRigCodec.HasSize(png[..20], side, side), Is.False);
        foreach (var at in new[] { 0, 1, 7, 11, 12 })
        {
            var broken = (byte[]) png.Clone();
            broken[at] ^= 1;
            Assert.That(BodyRigCodec.HasSize(broken, side, side), Is.False, $"Byte {at} isn't looked at.");
            Assert.That(BodyRigCodec.FromPng(broken, BodyRigRules.FrameSize, BodyRigTestPixels.Read), Is.Null);
        }
    }

    /// <summary>A 64 canvas counts only what lies inside the frame towards the minimum size.</summary>
    [Test]
    public void SizeCountsOnlyTheFrame()
    {
        var rig = new BodyRigData { Canvas = BodyRigRules.MaxCanvas, FrameX = 32, FrameY = 32 };
        rig.Parts.Add(Block("torso", BodyRigKind.Torso, -1, rig.Canvas, 0, 0, 30, 30));
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-small"));

        rig.FrameX = 0;
        rig.FrameY = 0;
        Assert.That(Check(rig), Is.Null);
    }

    [Test]
    public void ValidationTidies()
    {
        var rig = Simple();
        rig.Parts[0].Pixels[0] = 200;
        rig.Parts[0].Name = "  a\nname  ";
        Assert.That(Check(rig), Is.Null);
        Assert.That(rig.Parts[0].Pixels[0], Is.Zero, "a transparent pixel keeps no colour");
        Assert.That(rig.Parts[0].Name, Does.Not.Contain("\n"));

        // What a kind always does isn't stored, so a hand marked as holding is the same body as one that isn't.
        rig = Simple();
        rig.Parts.Add(Block("hand", BodyRigKind.Hand, 0, rig.Canvas, 0, 0, 1, 1));
        rig.Parts[2].Abilities = BodyRigAbility.Holds;
        Assert.That(Check(rig), Is.Null);
        Assert.That(rig.Parts[2].Abilities, Is.EqualTo(BodyRigAbility.None));
        Assert.That(BodyRigRules.Can(rig.Parts[2], BodyRigAbility.Holds), Is.True);
    }

    /// <summary>Only parts that take the skin colour change, and only in colour.</summary>
    [Test]
    public void TintChangesOnlySkinColour()
    {
        var rig = Simple();
        rig.Parts[0].Tint = BodyRigTint.Skin;
        var tinted = BodyRigRules.Tint(rig, new Color(0.5f, 1f, 0f), Color.White);
        Assert.That(tinted.Parts[1].Pixels, Is.EqualTo(rig.Parts[1].Pixels), "a part without skin keeps its colours");

        var o = BodyRigRules.PixelIndex(rig.Canvas, 0, 20, 20);
        Assert.Multiple(() =>
        {
            Assert.That(tinted.Parts[0].Pixels[o], Is.EqualTo((byte) (rig.Parts[0].Pixels[o] * 0.5f)));
            Assert.That(tinted.Parts[0].Pixels[o + 1], Is.EqualTo(rig.Parts[0].Pixels[o + 1]));
            Assert.That(tinted.Parts[0].Pixels[o + 2], Is.Zero);
            for (var i = 3; i < rig.Parts[0].Pixels.Length; i += 4)
            {
                Assert.That(tinted.Parts[0].Pixels[i], Is.EqualTo(rig.Parts[0].Pixels[i]), "alpha stays");
            }
        });

        Assert.That(rig.Parts[0].Pixels[o], Is.Not.EqualTo(tinted.Parts[0].Pixels[o]), "the original is untouched");
    }

    [Test]
    public void CodecRoundTrips([Values(false, true)] bool png, [Values(BodyRigRules.FrameSize, BodyRigRules.MaxCanvas)] int canvas)
    {
        var rig = Simple(canvas);
        // Off the corner on a 64 canvas, still around both blocks.
        rig.FrameX = canvas == BodyRigRules.FrameSize ? 0 : 1;
        rig.FrameY = canvas == BodyRigRules.FrameSize ? 0 : 2;
        rig.Parts[1].Depth[2] = BodyRigDepth.Front;
        rig.Parts[1].Order[3] = 7;
        rig.Parts[1].WearAll(BodyRigWear.Head);
        rig.Parts[1].Wears[3] = BodyRigWear.LFoot;
        rig.Parts[1].Side = BodyRigSide.Left;
        rig.Parts[1].Tint = BodyRigTint.Eyes;
        rig.Parts.Add(Block("tail", BodyRigKind.Tail, 0, canvas, 0, 0, 1, 1));
        rig.Parts[2].Abilities = BodyRigAbility.Holds | BodyRigAbility.Moves;
        rig.Parts.Add(Block("segment", BodyRigKind.Segment, 0, canvas, 0, 0, 1, 1));
        rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, X = { [1] = -3 }, Y = { [2] = 5 }, Hidden = true });
        Assert.That(Check(rig), Is.Null);

        var bytes = BodyRigCodec.Encode(rig, png);
        var decoded = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read);
        Assert.That(decoded, Is.Not.Null);
        Assert.That(BodyRigCodec.Encode(decoded!, png), Is.EqualTo(bytes));
        Assert.That(BodyRigCodec.Encode(decoded!, false), Is.EqualTo(BodyRigCodec.Encode(rig, false)));
        Assert.That(decoded!.Anchors[0].X[1], Is.EqualTo(-3));
        Assert.That(decoded.Anchors[0].Hidden, Is.True);
        Assert.That(decoded.Parts[1].Tint, Is.EqualTo(BodyRigTint.Eyes));
        Assert.That(decoded.Parts[1].Wears, Is.EqualTo(rig.Parts[1].Wears));
        Assert.That(decoded.Parts[2].Abilities, Is.EqualTo(BodyRigAbility.Holds | BodyRigAbility.Moves));
        Assert.That(decoded.Parts[3].Kind, Is.EqualTo(BodyRigKind.Segment));
        Assert.That(((byte) BodyRigKind.Tail, (byte) BodyRigKind.Segment), Is.EqualTo(((byte) 7, (byte) 8)), "Stored bodies hold kinds by number.");
    }

    /// <summary>Turned items, items hidden in some facings and what frames do to items are stored; other bodies are stored as they were.</summary>
    [Test]
    public void TurnedItemsAreStored([Values] bool png)
    {
        var rig = Simple();
        rig.Parts.Add(Block("tail", BodyRigKind.Tail, 0, rig.Canvas, 0, 0, 1, 1));
        rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, X = { [1] = -3 }, Hidden = true });
        rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Sit", Frames = { new BodyRigFrame() } });
        rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Loop, Name = "Wag", Part = 2, Frames = { new BodyRigFrame() } });
        Assert.That(Check(rig), Is.Null);
        Assert.That(BodyRigCodec.Encode(rig, png)[4], Is.EqualTo(7), "Its hash would change.");

        rig.Anchors[0].Hidden = false;
        rig.Anchors[0].Hides[2] = true;
        rig.Anchors[0].Turn[3] = -90;
        var frame = rig.Animations[0].Frames[0];
        frame.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hair, Turn = { [0] = 405 }, Y = { [0] = 6 }, Hides = { [1] = true } });
        frame.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Belt });
        // A loop of the tail does nothing to what is on the back.
        rig.Animations[1].Frames[0].Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, X = { [0] = 1 } });
        Assert.That(Check(rig), Is.Null);
        Assert.That(frame.Anchors, Has.Count.EqualTo(1), "What changes nothing isn't kept.");
        Assert.That(rig.Animations[1].Frames[0].Anchors, Is.Empty);

        var bytes = BodyRigCodec.Encode(rig, png);
        var read = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read)!;
        Assert.That(BodyRigCodec.Encode(read, png), Is.EqualTo(bytes));
        Assert.That(read.Anchors[0].Turn, Is.EqualTo(new[] { 0, 0, 0, 270 }));
        Assert.That(read.Anchors[0].Hides, Is.EqualTo(new[] { false, false, true, false }));
        var hair = read.Animations[0].Frames[0].GetAnchor(BodyRigAnchorSlot.Hair)!;
        Assert.That((hair.Turn[0], hair.Y[0], hair.Hides[1]), Is.EqualTo((45, 6, true)));

        // A body may turn items and have no animations.
        rig.Animations.Clear();
        Assert.That(BodyRigCodec.Decode(BodyRigCodec.Encode(rig, png), BodyRigTestPixels.Read), Is.Not.Null);
    }

    /// <summary>Anatomy and flipped items are stored in a version of their own; bodies without any are stored as they were.</summary>
    [Test]
    public void AnatomyIsStored([Values] bool png)
    {
        var rig = Simple();
        rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Turn = { [0] = 90 } });
        rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Sit", Frames = { new BodyRigFrame() } });
        Assert.That(Check(rig), Is.Null);
        Assert.That(BodyRigCodec.Encode(rig, png)[4], Is.EqualTo(8), "Its hash would change.");

        rig.Anchors[0].Flips[1] = true;
        rig.Anchors[0].View[0] = 2;
        rig.Anchors.Add(new BodyRigAnchor
        {
            Slot = BodyRigAnchorSlot.Penis,
            Part = 1,
            Draw = BodyRigDraw.Under,
            View = { [0] = 3, [3] = 4 },
            Flips = { [0] = true, [2] = true },
            X = { [0] = -7 },
        });
        var frame = rig.Animations[0].Frames[0];
        frame.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Penis, Part = 1, Draw = BodyRigDraw.Over, View = { [2] = 1 } });
        Assert.That(Check(rig), Is.Null);
        Assert.That(rig.Anchors[0].View[0], Is.EqualTo(2), "An item can be seen from another side too.");
        Assert.That(frame.Anchors[0].Part, Is.EqualTo(-1), "It stays on its part in a frame.");
        Assert.That(frame.Anchors[0].Draw, Is.EqualTo(BodyRigDraw.Top));
        Assert.That(BodyRigPose.Carrier(rig, BodyRigAnchorSlot.Penis, -1), Is.EqualTo(1));

        var bytes = BodyRigCodec.Encode(rig, png);
        Assert.That(bytes[4], Is.EqualTo(9));
        var read = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read)!;
        Assert.That(BodyRigCodec.Encode(read, png), Is.EqualTo(bytes));
        var penis = read.GetAnchor(BodyRigAnchorSlot.Penis)!;
        Assert.That((penis.Part, penis.Draw, penis.X[0]), Is.EqualTo((1, BodyRigDraw.Under, -7)));
        Assert.That(penis.View, Is.EqualTo(new[] { 3, 0, 0, 4 }));
        Assert.That(penis.Flips, Is.EqualTo(new[] { true, false, true, false }));
        Assert.That(read.GetAnchor(BodyRigAnchorSlot.Back)!.Flips, Is.EqualTo(new[] { false, true, false, false }));
        Assert.That(read.Animations[0].Frames[0].GetAnchor(BodyRigAnchorSlot.Penis)!.View[2], Is.EqualTo(1));
    }

    /// <summary>A part's own colour is stored in a version of its own; bodies without any are stored as they were.</summary>
    [Test]
    public void OwnColoursAreStored([Values] bool png)
    {
        var rig = Simple();
        rig.Parts[0].Tint = BodyRigTint.Skin;
        rig.Parts[0].Colour = 0x123456;
        Assert.That(Check(rig), Is.Null);
        Assert.That(BodyRigCodec.Encode(rig, png)[4], Is.EqualTo(4), "Its hash would change.");

        rig.Parts[1].Tint = BodyRigTint.Custom;
        rig.Parts[1].Colour = 0xFE8001;
        Assert.That(Check(rig), Is.Null);
        var bytes = BodyRigCodec.Encode(rig, png);
        Assert.That(bytes[4], Is.EqualTo(10));
        var read = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read)!;
        Assert.That(BodyRigCodec.Encode(read, png), Is.EqualTo(bytes));
        Assert.That(read.Parts[1].Tint, Is.EqualTo(BodyRigTint.Custom));
        Assert.That(read.Parts[1].Colour, Is.EqualTo(0xFE8001));
        Assert.That(read.Parts[0].Colour, Is.EqualTo(BodyRigRules.White), "Only a colour that shows is stored.");
        Assert.That(read.Clone().Parts[1].Colour, Is.EqualTo(0xFE8001));

        // An older version had no room for it.
        bytes[4] = 9;
        Assert.That(BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read), Is.Null);

        rig.Parts[1].Colour = 0x1000000;
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-invalid"));
        rig.Parts[1].Colour = -1;
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-invalid"));
    }

    /// <summary>A part's own colour is the same on every wearer, and nothing is lost between it and the colour picked.</summary>
    [Test]
    public void OwnColoursTint()
    {
        var rig = Simple();
        rig.Parts[1].Tint = BodyRigTint.Custom;
        rig.Parts[1].Colour = 0xFF0000;
        var tinted = BodyRigRules.Tint(rig, Color.Blue, Color.Green);
        Assert.That(tinted.Parts[0].Pixels, Is.EqualTo(rig.Parts[0].Pixels));
        for (var i = 0; i < rig.Parts[1].Pixels.Length; i += 4)
        {
            Assert.That(tinted.Parts[1].Pixels[i], Is.EqualTo(rig.Parts[1].Pixels[i]));
            Assert.That(tinted.Parts[1].Pixels[i + 1], Is.Zero);
            Assert.That(tinted.Parts[1].Pixels[i + 3], Is.EqualTo(rig.Parts[1].Pixels[i + 3]));
        }

        for (var value = 0; value <= byte.MaxValue; value++)
        {
            var colour = value << 16 | (255 - value) << 8 | value;
            Assert.That(BodyRigRules.ToColour(BodyRigRules.FromColour(colour)), Is.EqualTo(colour));
        }
    }

    [Test]
    public void BrokenAnatomyIsRejected()
    {
        foreach (var broken in new[]
                 {
                     new BodyRigAnchor { Slot = BodyRigAnchorSlot.Breasts },
                     new BodyRigAnchor { Slot = BodyRigAnchorSlot.Breasts, Part = 2 },
                     new BodyRigAnchor { Slot = BodyRigAnchorSlot.Breasts, Part = 0, View = { [1] = 5 } },
                     new BodyRigAnchor { Slot = BodyRigAnchorSlot.Breasts, Part = 0, View = { [1] = -1 } },
                     new BodyRigAnchor { Slot = BodyRigAnchorSlot.Breasts, Part = 0, Flips = new bool[1] },
                     new BodyRigAnchor { Slot = BodyRigAnchorSlot.Breasts, Part = 0, Draw = (BodyRigDraw) 3 },
                 })
        {
            var rig = Simple();
            rig.Anchors.Add(broken);
            Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-invalid"));
        }

        var twice = Simple();
        twice.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Vagina, Part = 0 });
        twice.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Vagina, Part = 1 });
        Assert.That(Check(twice), Is.EqualTo("wg-body-rig-error-invalid"));

        // A second of one organ, which a later build may have, isn't taken for the first. The animations' count comes last.
        twice.Anchors.RemoveAt(1);
        var bytes = BodyRigCodec.Encode(twice, false);
        Assert.That(BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read), Is.Not.Null);
        Assert.That(bytes[^7], Is.Zero);
        bytes[^7] = 1;
        Assert.That(BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read), Is.Null);
    }

    /// <summary>Anatomy goes where the legs hang from, the hindmost of several.</summary>
    [Test]
    public void AnatomyFindsItsPart()
    {
        var rig = Simple();
        Assert.That(BodyRigAnatomy.DefaultPart(rig, BodyRigAnchorSlot.Penis), Is.Zero);
        rig.Parts.Add(Block("leg", BodyRigKind.Leg, 0, rig.Canvas, 0, 24, 2, 8));
        rig.Parts.Add(Block("foot", BodyRigKind.Foot, 2, rig.Canvas, 0, 30, 2, 2));
        Assert.That(BodyRigAnatomy.DefaultPart(rig, BodyRigAnchorSlot.Penis), Is.Zero);
        rig.Parts.Add(Block("barrel", BodyRigKind.None, 0, rig.Canvas, 8, 20, 20, 8));
        rig.Parts.Add(Block("hind leg", BodyRigKind.Leg, 4, rig.Canvas, 26, 24, 2, 8));
        Assert.That(BodyRigAnatomy.DefaultPart(rig, BodyRigAnchorSlot.Penis), Is.EqualTo(4));
        Assert.That(BodyRigAnatomy.DefaultPart(rig, BodyRigAnchorSlot.Breasts), Is.Zero);

        var anchor = BodyRigAnatomy.Default(rig, BodyRigAnchorSlot.Penis);
        Assert.That((anchor.Part, anchor.Draw), Is.EqualTo((4, BodyRigDraw.Over)));
        Assert.That(anchor.Hides, Is.EqualTo(new[] { true, true, false, false }));
        Assert.That(anchor.Y[2], Is.EqualTo(27 - 21), "Under the belly.");

        // The same point is found again, however it lies.
        var place = new BodyRigPlace { Flip = true, Turn = 90 };
        var point = new System.Numerics.Vector2(3, 1);
        Assert.That(place.Put(point), Is.EqualTo(new System.Numerics.Vector2(-1, -3)));
        Assert.That(place.Find(place.Put(point)), Is.EqualTo(point));

        // Mirrored, a side is seen from the other one.
        anchor.View[2] = 3;
        anchor.Flips[2] = true;
        anchor.CopyFacing(2, 3, true);
        Assert.That((anchor.View[3], anchor.Flips[3]), Is.EqualTo((4, true)));

        // It goes back to where it would be by itself once its part is taken away.
        rig.Anchors.Add(anchor);
        Content.Client._WG.CharacterStudio.StudioBody.Remove(rig, 4);
        Assert.That(rig.GetAnchor(BodyRigAnchorSlot.Penis), Is.Null);
    }

    [Test]
    public void BrokenFrameAnchorsAreRejected()
    {
        foreach (var anchor in new[]
                 {
                     new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, X = { [0] = 40 } },
                     new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand, Part = 1, X = { [0] = 1 } },
                     new BodyRigAnchor { Slot = BodyRigAnchorSlot.Mount, Part = 9, X = { [0] = 1 } },
                     new BodyRigAnchor { Slot = (BodyRigAnchorSlot) 99, X = { [0] = 1 } },
                     new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Turn = new int[1] },
                     new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Hides = null! },
                 })
        {
            var rig = Simple();
            rig.Animations.Add(new BodyRigAnimation { Frames = { new BodyRigFrame { Anchors = { anchor } } } });
            Assert.That(Check(rig), Is.Not.Null);
        }
    }

    /// <summary>Right angles are exact, and turning goes clockwise with down positive.</summary>
    [Test]
    public void PointsAreTurned()
    {
        var point = new System.Numerics.Vector2(1, 0);
        Assert.That(BodyRigPose.Turned(point, 90), Is.EqualTo(new System.Numerics.Vector2(0, 1)));
        Assert.That(BodyRigPose.Turned(point, -180), Is.EqualTo(new System.Numerics.Vector2(-1, 0)));
        Assert.That(BodyRigPose.Turned(point, 630), Is.EqualTo(new System.Numerics.Vector2(0, -1)));
        Assert.That(BodyRigPose.Turned(point, 45).X, Is.EqualTo(0.7071f).Within(0.001f));
    }

    /// <summary>
    /// Items are drawn larger or smaller in steps, never smaller where they can be a weapon, and only as the body stands.
    /// Only a body that scales something is stored in the version that can hold it.
    /// </summary>
    [Test]
    public void ItemsAreScaled()
    {
        var rig = Simple();
        var plain = BodyRigCodec.Encode(rig, false);
        rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Head, Scale = 150, X = { [0] = 2 } });
        Assert.That(Check(rig), Is.Null);
        var bytes = BodyRigCodec.Encode(rig, false);
        Assert.That(bytes[4], Is.EqualTo(11));
        Assert.That(plain[4], Is.LessThan(11));
        var read = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read)!;
        Assert.That(read.GetAnchor(BodyRigAnchorSlot.Head)!.Scale, Is.EqualTo(150));
        Assert.That(BodyRigCodec.Encode(read, false), Is.EqualTo(bytes));

        foreach (var (slot, scale) in new[]
                 {
                     (BodyRigAnchorSlot.Head, 25), (BodyRigAnchorSlot.Head, 225), (BodyRigAnchorSlot.Head, 110),
                     (BodyRigAnchorSlot.Back, 75), (BodyRigAnchorSlot.Belt, 75), (BodyRigAnchorSlot.Hair, 150),
                 })
        {
            var bad = Simple();
            bad.Anchors.Add(new BodyRigAnchor { Slot = slot, Scale = scale });
            Assert.That(Check(bad), Is.EqualTo("wg-body-rig-error-invalid"), $"{slot} at {scale}%");
        }

        var larger = Simple();
        larger.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Scale = 200 });
        Assert.That(Check(larger), Is.Null, "What must be seen can still be larger.");

        // A frame has the standing body's size.
        var posed = Simple();
        posed.Animations.Add(new BodyRigAnimation
        {
            Frames = { new BodyRigFrame { Anchors = { new BodyRigAnchor { Slot = BodyRigAnchorSlot.Head, Scale = 50, X = { [0] = 1 } } } } },
        });
        Assert.That(Check(posed), Is.Null);
        Assert.That(posed.Animations[0].Frames[0].Anchors[0].Scale, Is.EqualTo(BodyRigRules.FullScale));

        // A scaled point is found again, however it lies.
        var place = new BodyRigPlace();
        place.Add(new BodyRigAnchor { Scale = 200, Flips = { [0] = true }, Turn = { [0] = 90 } }, 0);
        var point = new System.Numerics.Vector2(3, 1);
        Assert.That(place.Put(point), Is.EqualTo(new System.Numerics.Vector2(-2, -6)));
        Assert.That(place.Find(place.Put(point)), Is.EqualTo(point));
        Assert.That(new BodyRigPlace().Factor, Is.EqualTo(1));
    }

    /// <summary>A body saved before abilities, skin and frames, or before clothing per slot, still reads.</summary>
    [Test]
    public void CodecReadsOlderVersions([Values(1, 2, 3)] int version)
    {
        var rig = Simple();
        var bytes = BodyRigCodec.Encode(rig, false);

        // Before 4 there were no gear mounts, before 3 one worn part, and 1 had no abilities, skin or frame count: take
        // them out of each part.
        var old = new System.Collections.Generic.List<byte>(bytes[..10]);
        old[4] = (byte) version;
        var at = 10;
        for (var p = 0; p < rig.Parts.Count; p++)
        {
            var nameLength = bytes[at];
            var fixedBytes = 1 + nameLength + 4;
            old.AddRange(bytes[at..(at + fixedBytes)]);
            at += fixedBytes;
            if (version > 2)
                old.AddRange(bytes[at..(at + 3)]);

            at += 3;
            if (version > 1)
                old.AddRange(bytes[at..(at + 2)]);

            at += 2 + 1;
            old.AddRange(bytes[at..(at + 8)]);
            at += 8;
            if (version > 1)
                old.AddRange(bytes[at..(at + 3)]);

            at += 3;
            var length = BitConverter.ToInt32(bytes, at);
            old.AddRange(bytes[at..(at + 4 + length)]);
            at += 4 + length;
        }

        old.AddRange(bytes[at..]);
        var decoded = BodyRigCodec.Decode(old.ToArray(), BodyRigTestPixels.Read);
        Assert.That(decoded, Is.Not.Null);
        Assert.That(BodyRigCodec.Encode(decoded!, false), Is.EqualTo(bytes));
    }

    /// <summary>A part with more frames than are supported yet is refused rather than shown wrong.</summary>
    [Test]
    public void CodecRefusesAnimatedParts()
    {
        var rig = Simple();
        var bytes = BodyRigCodec.Encode(rig, false);
        var frames = 10 + 1 + bytes[10] + 7 + 2 + 1 + 8;
        Assert.That(bytes[frames], Is.EqualTo(1), "the test should find the first part's frame count");
        bytes[frames] = 2;
        Assert.That(BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read), Is.Null);
    }

    [Test]
    public void CodecRejectsGarbage()
    {
        var bytes = BodyRigCodec.Encode(Simple(), true);
        Assert.That(BodyRigCodec.Decode(bytes[..^3], BodyRigTestPixels.Read), Is.Null);
        Assert.That(BodyRigCodec.Decode(Array.Empty<byte>(), BodyRigTestPixels.Read), Is.Null);
        Assert.That(BodyRigCodec.Decode(null, BodyRigTestPixels.Read), Is.Null);

        var random = new byte[2000];
        new Random(3).NextBytes(random);
        Assert.That(BodyRigCodec.Decode(random, BodyRigTestPixels.Read), Is.Null);
    }

    /// <summary>The two-pass transform matches a search over every pixel, distance and nearest alike.</summary>
    [Test]
    public void DistanceMatchesBruteForce([Values(0, 1, 2, 3)] int seed)
    {
        const int width = 37;
        const int height = 29;
        var random = new Random(seed);
        var mask = new bool[width * height];
        var density = seed == 0 ? 0 : seed * 0.03;
        for (var i = 0; i < mask.Length; i++)
        {
            mask[i] = random.NextDouble() < density;
        }

        var field = BodyRigDistance.Compute(mask, width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var best = int.MaxValue;
                for (var i = 0; i < mask.Length; i++)
                {
                    if (!mask[i])
                        continue;

                    var dx = i % width - x;
                    var dy = i / width - y;
                    best = Math.Min(best, dx * dx + dy * dy);
                }

                var at = y * width + x;
                Assert.That(field.Squared[at], Is.EqualTo(best), $"{x},{y}");
                if (best == int.MaxValue)
                {
                    Assert.That(field.Nearest[at], Is.EqualTo(-1));
                    continue;
                }

                var nearest = field.Nearest[at];
                Assert.That(mask[nearest], Is.True);
                var ndx = nearest % width - x;
                var ndy = nearest / width - y;
                Assert.That(ndx * ndx + ndy * ndy, Is.EqualTo(best), $"nearest of {x},{y}");
            }
        }
    }

    /// <summary>What is more than a human has costs points and what is less gives some back; without a budget nothing is refused.</summary>
    [Test]
    public void PartsCostPoints()
    {
        var costs = new BodyRigCosts(3, 2, 1, 1, 4);
        var rig = Simple();
        Assert.That(BodyRigRules.Cost(rig, costs), Is.EqualTo(-4), "No hands and no legs.");
        for (var i = 0; i < 4; i++)
        {
            rig.Parts.Add(Block("hand", BodyRigKind.Hand, 0, rig.Canvas, 4 + i * 4, 12, 3, 3));
        }

        Assert.That(BodyRigRules.Cost(rig, costs), Is.EqualTo(2 * 3 - 2));
        Assert.That(BodyRigRules.Cost(Simple(BodyRigRules.MaxCanvas), costs), Is.EqualTo(-4 + 4));

        var limits = BodyRigRules.Limits.Default with { Costs = costs };
        Assert.That(BodyRigRules.Validate(rig.Clone(), limits), Is.Null);
        Assert.That(BodyRigRules.Validate(rig.Clone(), limits with { Budget = 4 }), Is.Null);
        Assert.That(BodyRigRules.Validate(rig.Clone(), limits with { Budget = 3 }), Is.EqualTo("wg-body-rig-error-budget"));
        Assert.That(BodyRigRules.Validate(rig.Clone(), BodyRigRules.Limits.Widest), Is.Null, "A body that was saved before there was a budget.");
    }

    [Test]
    public void CleaningANameAgainChangesNothing()
    {
        var letters = new string('x', BodyRigRules.MaxNameLength - 1);
        foreach (var name in new[] { letters + " y", letters + "😀" })
        {
            Assert.That(BodyRigRules.CleanName(name), Is.EqualTo(letters));
        }
    }

    [Test]
    public void HashesAreHex()
    {
        Assert.That(BodyRigRules.IsValidHash(new string('a', BodyRigRules.HashLength)), Is.True);
        Assert.That(BodyRigRules.IsValidHash(new string('A', BodyRigRules.HashLength)), Is.False);
        Assert.That(BodyRigRules.IsValidHash("local-1"), Is.False);
        Assert.That(BodyRigRules.IsValidHash(null), Is.False);
    }
}
