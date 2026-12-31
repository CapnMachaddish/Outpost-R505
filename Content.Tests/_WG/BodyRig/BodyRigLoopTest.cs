using System;
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.CharacterStudio;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.BodyRig;

/// <summary>The loops of a body's parts: how they are stored, checked, drawn in runs of their own and kept right by edits.</summary>
[TestFixture]
[TestOf(typeof(BodyRigLoops))]
public sealed class BodyRigLoopTest
{
    private const int Size = BodyRigRules.FrameSize;

    /// <summary>A part taken off the one that loops takes nothing of the loop along.</summary>
    [Test]
    public void LoopsLetGoOfDetachedParts()
    {
        var document = new StudioDocument();
        var body = _template.Clone();
        var root = StudioBody.Add(body, 0, "Ear");
        var tip = StudioBody.Add(body, root, "Tip");
        body.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Loop, Part = root, Name = "Twitch" });
        var frame = new BodyRigFrame();
        frame.Ensure(root).X[0] = 1;
        frame.Ensure(tip).X[0] = 2;
        body.Animations[^1].Frames.Add(frame);
        document.NewBody(body, "Body");

        document.EditBody(edited => edited.Parts[tip].Name = "Still on it");
        Assert.That(document.Body!.Animations[^1].Frames[0].Parts, Has.Count.EqualTo(2));
        document.EditBody(edited => edited.Parts[tip].Parent = 0);
        Assert.That(document.Body!.Animations[^1].Frames[0].Parts.Select(p => p.Part), Is.EqualTo(new[] { root }));
        document.Undo();
        Assert.That(document.Body!.Animations[^1].Frames[0].Parts, Has.Count.EqualTo(2));
    }

    private static readonly int[] Up = { -1, -1, -1, -1 };

    private BodyRigHuman _human = default!;
    private BodyRigData _template = default!;
    private int _torso;
    private int _tail;
    private int _tip;

    [OneTimeSetUp]
    public void LoadHuman()
    {
        var sheets = BodyRigTestPixels.HumanSheets();
        _human = new BodyRigHuman(sheets);
        _template = BodyRigHuman.Template(sheets);
        _torso = _template.Parts.FindIndex(part => part.Kind == BodyRigKind.Torso);
        _tail = _template.Parts.Count;
        _tip = _tail + 1;
    }

    /// <summary>A human with a tail, behind in all facings but north, and a tip on it.</summary>
    private BodyRigData Body()
    {
        var rig = _template.Clone();
        rig.Parts.Add(Block("Tail", BodyRigKind.Tail, _torso, 20, 18, 6, 3, 120));
        rig.Parts.Add(Block("Tip", BodyRigKind.None, _tail, 26, 16, 3, 3, 200));
        for (var part = _tail; part <= _tip; part++)
        {
            rig.Parts[part].Depth = new[] { BodyRigDepth.Behind, BodyRigDepth.Front, BodyRigDepth.Behind, BodyRigDepth.Behind };
        }

        return rig;
    }

    private static BodyRigPart Block(string name, BodyRigKind kind, int parent, int left, int top, int width, int height, byte shade)
    {
        return new BodyRigPart { Name = name, Kind = kind, Parent = parent, Pixels = Sheet(left, top, width, height, shade) };
    }

    private static byte[] Sheet(int left, int top, int width, int height, byte shade)
    {
        var sheet = new byte[BodyRigRules.SheetBytes(Size)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var y = top; y < top + height; y++)
            {
                for (var x = left; x < left + width; x++)
                {
                    var at = sheet.AsSpan(BodyRigRules.PixelIndex(Size, f, x, y), 4);
                    at.Fill(shade);
                    at[3] = 255;
                }
            }
        }

        return sheet;
    }

    private static BodyRigFrame Moved(int part, int time = 100)
    {
        return new BodyRigFrame { Time = time, Parts = { new BodyRigFramePart { Part = part, Y = (int[]) Up.Clone() } } };
    }

    private static BodyRigAnimation Loop(int part, string name, BodyRigWhen when, params BodyRigFrame[] frames)
    {
        return new BodyRigAnimation { Trigger = BodyRigTrigger.Loop, Part = part, Name = name, When = when, Frames = frames.ToList() };
    }

    /// <summary>The body with a tail that always sways and wags when its player wants.</summary>
    private BodyRigData Wagger()
    {
        var rig = Body();
        var redrawn = Moved(_tail);
        redrawn.Parts.Add(new BodyRigFramePart { Part = _tip, Pixels = Sheet(25, 14, 3, 3, 90) });
        rig.Animations.Add(Loop(_tail, "Sway", BodyRigWhen.Always, Moved(_tail), Moved(_tip, 10000)));
        var wag = Loop(_tail, "Wag", BodyRigWhen.Button, redrawn);
        wag.Play = BodyRigPlay.Hold;
        rig.Animations.Add(wag);
        return rig;
    }

    private static string Check(BodyRigData rig)
    {
        return BodyRigRules.Validate(rig, BodyRigRules.Limits.Default);
    }

    [Test]
    public void StoresLoops([Values] bool png)
    {
        var rig = Wagger();
        Assert.That(Check(rig), Is.Null);
        var bytes = BodyRigCodec.Encode(rig, png);
        Assert.That(bytes[4], Is.EqualTo(7));
        var read = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read)!;
        Assert.That(BodyRigCodec.Encode(read, false), Is.EqualTo(BodyRigCodec.Encode(rig, false)));
        Assert.Multiple(() =>
        {
            Assert.That(read.Animation(BodyRigTrigger.Loop)!.Part, Is.EqualTo(_tail));
            Assert.That(read.Animation(BodyRigTrigger.Loop)!.Name, Is.EqualTo("Sway"));
            Assert.That(read.Animation(BodyRigTrigger.Loop, 1)!.When, Is.EqualTo(BodyRigWhen.Button));
            Assert.That(read.Animation(BodyRigTrigger.Loop, 1)!.Play, Is.EqualTo(BodyRigPlay.Hold));
            Assert.That(read.Frames(BodyRigTrigger.Loop)![1].Time, Is.EqualTo(10000));
        });
        for (var length = BodyRigCodec.Encode(Body(), png).Length; length < bytes.Length; length += 5)
        {
            Assert.That(BodyRigCodec.Decode(bytes.AsSpan(0, length).ToArray(), BodyRigTestPixels.Read), Is.Null);
        }

        // Bodies made before are stored as they were.
        var walker = Body();
        walker.Animations.Add(new BodyRigAnimation { Frames = { Moved(_tail) } });
        Assert.That(BodyRigCodec.Encode(walker, false)[4], Is.EqualTo(5));
        Assert.That(BodyRigCodec.Encode(Body(), false)[4], Is.EqualTo(4));
    }

    [Test]
    public void RejectsBadLoops()
    {
        var arm = _template.Parts.FindIndex(part => part.Kind == BodyRigKind.Arm);
        Bad("wg-body-rig-error-invalid", rig => rig.Animations[0].Part = -1);
        Bad("wg-body-rig-error-invalid", rig => rig.Animations[0].Part = 60);
        Bad("wg-body-rig-error-invalid", rig => rig.Animations[0].When = (BodyRigWhen) 9);
        Bad("wg-body-rig-error-invalid", rig => rig.Animations[0].Frames[0].Time = 10001);
        Bad("wg-body-rig-error-loop-nested", rig => rig.Animations[1].Part = _tip);
        Bad(BodyRigRules.PoseNameError, rig => rig.Animations[1].Name = "sway");
        Bad(BodyRigRules.PoseNameError, rig => rig.Animations.Add(new BodyRigAnimation
        {
            Trigger = BodyRigTrigger.Pose, Name = "Wag", Frames = { new BodyRigFrame() },
        }));
        Bad("wg-body-rig-error-total-loop-frames", rig => Add(rig, 4, 8));
        Bad("wg-body-rig-error-loops", rig => Add(rig, BodyRigRules.MaxLoopsCap - 1, 1));
        Alone("wg-body-rig-error-loop-torso", _torso);
        Alone("wg-body-rig-error-loop-clothing", arm);
        Assert.That(BodyRigRules.Validate(Wagger(), BodyRigRules.Limits.Default with { MaxLoops = 1 }), Is.EqualTo("wg-body-rig-error-loops"));
        Assert.That(BodyRigRules.Validate(Wagger(), BodyRigRules.Limits.Default with { MaxLoops = 0 }), Is.EqualTo("wg-body-rig-error-loops-off"));

        // An arm without clothing, or drawn over it, may loop.
        var bare = Body();
        bare.Animations.Add(Loop(arm, "Flail", BodyRigWhen.Always, Moved(arm)));
        foreach (var part in StudioBody.Subtree(bare, arm))
        {
            bare.Parts[part].WearAll(BodyRigWear.Under);
        }

        Assert.That(Check(bare), Is.Null);

        // The walk and the loops have frames enough of their own.
        var full = Wagger();
        full.Animations.Clear();
        for (var i = 0; i < 4; i++)
        {
            var pose = new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = $"Pose {i}" };
            pose.Frames.AddRange(Enumerable.Range(0, 8).Select(_ => new BodyRigFrame()));
            full.Animations.Add(pose);
        }

        Add(full, 4, 8);
        Assert.That(Check(full), Is.Null);
        Assert.That(BodyRigCodec.Decode(BodyRigCodec.Encode(full, true), BodyRigTestPixels.Read), Is.Not.Null);

        void Bad(string error, Action<BodyRigData> spoil)
        {
            var rig = Wagger();
            spoil(rig);
            Assert.That(Check(rig), Is.EqualTo(error));
        }

        void Alone(string error, int part)
        {
            var rig = Body();
            rig.Animations.Add(Loop(part, "Alone", BodyRigWhen.Always, new BodyRigFrame()));
            Assert.That(Check(rig), Is.EqualTo(error));
            Assert.That(BodyRigRules.IsDrawable(error), Is.True);
            Assert.That(BodyRigLoops.Of(rig), Is.Empty, "It is drawn without.");
        }

        void Add(BodyRigData rig, int loops, int frames)
        {
            for (var i = 0; i < loops; i++)
            {
                rig.Animations.Add(Loop(_tail, $"More {i}", BodyRigWhen.Moving,
                    Enumerable.Range(0, frames).Select(_ => new BodyRigFrame()).ToArray()));
            }
        }
    }

    /// <summary>A loop can't be used to hide the body.</summary>
    [Test]
    public void LoopsCannotHideTheBody()
    {
        var rig = new BodyRigData();
        rig.Parts.Add(Block("Speck", BodyRigKind.Torso, -1, 15, 15, 1, 1, 80));
        rig.Parts.Add(Block("All", BodyRigKind.None, 0, 8, 8, 16, 16, 80));
        rig.Animations.Add(Loop(1, "Blink", BodyRigWhen.Always, new BodyRigFrame { Parts = { new BodyRigFramePart { Part = 1, Y = new[] { 2, 2, 2, 2 } } } }));
        Assert.That(Check(rig), Is.Null);
        rig.Animations[0].Frames.Add(new BodyRigFrame { Parts = { new BodyRigFramePart { Part = 1, Pixels = new byte[BodyRigRules.SheetBytes(Size)] } } });
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-small-loop"));

        // Nor by fading it.
        var faint = (byte[]) rig.Parts[1].Pixels.Clone();
        for (var i = 3; i < faint.Length; i += 4)
        {
            faint[i] = Math.Min(faint[i], (byte) 1);
        }

        rig.Animations[0].Frames[1] = new BodyRigFrame { Parts = { new BodyRigFramePart { Part = 1, Pixels = faint } } };
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-small-loop"));
        rig.Animations[0].Frames[1] = new BodyRigFrame { Parts = { new BodyRigFramePart { Part = 1, X = new[] { 0, 32, 0, 0 } } } };
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-small-loop"));

        // Nor together with a pose that carries it off.
        rig.Animations[0].Frames.RemoveAt(1);
        rig.Animations.Insert(0, new BodyRigAnimation
        {
            Frames = { new BodyRigFrame { Parts = { new BodyRigFramePart { Part = 0, Y = new[] { 16, 16, 16, 16 } } } } },
        });
        Assert.That(Check(rig), Is.Null, "Eight rows of sixteen are left, and the loop takes two.");
        rig.Animations[0].Frames[0].Parts[0].Y = new[] { 21, 21, 21, 21 };
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-small-frame"));
    }

    /// <summary>The body with a tail whose first loop waits, and a second that follows the third.</summary>
    private BodyRigData Waiter()
    {
        var rig = Body();
        rig.Animations.Add(Loop(_tail, "Sway", BodyRigWhen.Always, Moved(_tail), Moved(_tip)));
        rig.Animations.Add(Loop(_tail, "Glow", BodyRigWhen.Standing, Moved(_tip)));
        rig.Animations.Add(Loop(_tail, "Puff", BodyRigWhen.Standing, Moved(_tail)));
        (rig.Animations[0].ShortestWait, rig.Animations[0].LongestWait) = (1500, 300000);
        rig.Animations[1].Follows = 2;
        return rig;
    }

    private static IEnumerable<(string, int, int, int)> Timing(BodyRigData rig)
    {
        return rig.Animations.Select(loop => (loop.Name, loop.ShortestWait, loop.LongestWait, loop.Follows));
    }

    [Test]
    public void StoresWaitsAndFollowers([Values] BodyRigForm form)
    {
        var rig = Waiter();
        Assert.That(Check(rig), Is.Null, "It is a good body.");
        BodyRigData Read(byte[] data) => form == BodyRigForm.Packed
            ? BodyRigCodec.Unpack(data, BodyRigCaps.Ordinary, out _)
            : BodyRigCodec.Decode(data, BodyRigTestPixels.Read);
        var bytes = BodyRigCodec.Encode(rig, form);
        Assert.That(bytes[4], Is.EqualTo(13), "It needs that version.");
        var expected = new[] { ("Sway", 1500, 300000, -1), ("Glow", 0, 0, 2), ("Puff", 0, 0, -1) };
        Assert.That(Timing(Read(bytes)!), Is.EqualTo(expected), "They are read back.");
        Assert.That(Timing(rig.Clone()), Is.EqualTo(expected), "A copy has them.");

        // Neither changes anything for a body without: what is stored of it, and so its hash, stays.
        var plain = Waiter();
        plain.Animations[0].ShortestWait = plain.Animations[0].LongestWait = 0;
        plain.Animations[1].Follows = -1;
        Assert.That(BodyRigCodec.Encode(plain, form)[4], Is.EqualTo(7), "Loops alone are stored as before.");
        plain.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Orders = new BodyRigOrder[] { BodyRigOrder.Top, 0, 0, 0 } });
        rig.Anchors.Add(plain.Anchors[0].Clone());
        var (timed, without) = (BodyRigCodec.Encode(rig, form), BodyRigCodec.Encode(plain, form));
        Assert.That(without[4], Is.EqualTo(13), "Something else needs the version.");
        Assert.That(timed, Has.Length.EqualTo(without.Length + 7), "Two waits and a loop's number are all there is more.");

        // Values that no body has are refused.
        var at = Enumerable.Range(0, timed.Length - 7).First(i => timed[i] == 1 && timed[i + 2] == 1500 >> 8 && timed[i + 3] == (1500 & 255) && timed[i + 4] == 300000 >> 16);
        Bad(at, 3, "A mark there is none of.");
        Bad(at + 1, 5, "The shortest wait is over the longest.");
        Bad(at + 4, 5, "The longest is over what may be.");
        Bad(Enumerable.Range(at, timed.Length - at).Last(i => timed[i] == 2 && timed[i + 1] == 2) + 1, 3, "It follows a loop there isn't.");
        var none = (byte[]) timed.Clone();
        Array.Clear(none, at + 1, 6);
        Assert.That(Read(none), Is.Null, "Waits of nothing aren't written.");
        for (var length = at; length < timed.Length; length += 3)
        {
            Assert.That(Read(timed.AsSpan(0, length).ToArray()), Is.Null, $"Cut at {length}.");
        }

        void Bad(int index, byte value, string why)
        {
            var broken = (byte[]) timed.Clone();
            broken[index] = value;
            Assert.That(Read(broken), Is.Null, why);
        }
    }

    /// <summary>Waits and followers are kept within bounds, and cleared where they don't apply.</summary>
    [Test]
    public void TidiesWaitsAndFollowers()
    {
        void Becomes(Action<BodyRigData> change, int number, (int, int, int) expected, string why)
        {
            var rig = Waiter();
            change(rig);
            Assert.That(Check(rig), Is.Null, why);
            var loop = rig.Animation(BodyRigTrigger.Loop, number)!;
            Assert.That((loop.ShortestWait, loop.LongestWait, loop.Follows), Is.EqualTo(expected), why);
            var again = BodyRigCodec.Encode(rig, false);
            Assert.That(Check(rig), Is.Null, why);
            Assert.That(BodyRigCodec.Encode(rig, false), Is.EqualTo(again), $"It stays so: {why}");
        }

        Becomes(rig => (rig.Animations[0].ShortestWait, rig.Animations[0].LongestWait) = (-5, 300001), 0, (0, 300000, -1), "They have bounds.");
        Becomes(rig => (rig.Animations[0].ShortestWait, rig.Animations[0].LongestWait) = (900, 0), 0, (900, 900, -1), "The longest isn't under the shortest.");
        Becomes(rig => (rig.Animations[1].ShortestWait, rig.Animations[1].LongestWait) = (1, 2), 1, (0, 0, 2), "One that follows has no waits.");
        Becomes(rig => rig.Animations[1].Follows = 1, 1, (0, 0, -1), "It can't follow itself.");
        Becomes(rig => rig.Animations[1].Follows = 7, 1, (0, 0, -1), "Nor what isn't there.");
        Becomes(rig => rig.Animations[1].Follows = -9, 1, (0, 0, -1), "Nor anything else.");
        Becomes(rig => rig.Animations[2].Follows = 0, 1, (0, 0, -1), "Nor one that follows another.");
        Becomes(rig => rig.Animations[2].Follows = 0, 2, (0, 0, 0), "Which that one may.");
        Becomes(rig => rig.Animations[2].When = BodyRigWhen.Button, 1, (0, 0, -1), "Nor one with a button.");
        Becomes(rig => rig.Animations[2].Play = BodyRigPlay.Once, 1, (0, 0, -1), "Nor one that ends.");
        Becomes(rig => rig.Animations[1].Play = BodyRigPlay.Hold, 1, (0, 0, -1), "One that ends follows none.");
        Becomes(rig => (rig.Animations[0].When, rig.Animations[0].Play) = (BodyRigWhen.Moving, BodyRigPlay.Once), 0, (0, 0, -1), "Nor does it wait.");
        Becomes(rig => (rig.Animations[0].When, rig.Animations[0].Play) = (BodyRigWhen.Button, BodyRigPlay.Loop), 0, (1500, 300000, -1), "One with a button may wait.");
        Becomes(rig => rig.Animations[1].When = BodyRigWhen.Button, 1, (0, 0, 2), "And follow.");

        var pose = Body();
        pose.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Nod", Frames = { new BodyRigFrame() }, ShortestWait = 5, LongestWait = 9, Follows = 0 });
        Assert.That(Check(pose), Is.Null, "It is a good body.");
        Assert.That(Timing(pose), Is.EqualTo(new[] { ("Nod", 0, 0, -1) }), "Only loops have any of it.");
        Assert.That(BodyRigCodec.Encode(pose, false)[4], Is.EqualTo(6), "It is stored as before.");
    }

    /// <summary>Whatever happens to a body's loops and parts, one that follows another follows the same one, or none.</summary>
    [Test]
    public void EditsKeepFollowersRight()
    {
        string Leader(BodyRigData rig, string name) => rig.Animations.Find(loop => loop.Name == name) is { Follows: >= 0 } loop
            ? rig.Animation(BodyRigTrigger.Loop, loop.Follows)!.Name
            : "";

        // A loop of its own on another part, before the others.
        BodyRigData Mixed()
        {
            var rig = Waiter();
            rig.Parts.Add(Block("Ear", BodyRigKind.None, _torso, 9, 2, 3, 3, 40));
            rig.Animations.Insert(0, Loop(rig.Parts.Count - 1, "Flick", BodyRigWhen.Always, Moved(rig.Parts.Count - 1)));
            rig.Animations[2].Follows = 3;
            Assert.That(Leader(rig, "Glow"), Is.EqualTo("Puff"), "It starts right.");
            return rig;
        }

        var body = Mixed();
        body.RemoveAnimations(loop => loop.Name == "Sway");
        Assert.That(Leader(body, "Glow"), Is.EqualTo("Puff"), "Another loop is gone.");
        body.RemoveAnimations(loop => loop.Name == "Puff");
        Assert.That(body.Animations.Find(loop => loop.Name == "Glow")!.Follows, Is.EqualTo(-1), "So is the one it followed.");

        body = Mixed();
        body.Animations.Find(loop => loop.Name == "Puff")!.Frames.Clear();
        Assert.That(Check(body), Is.Null, "It is a good body.");
        Assert.That(Leader(body, "Glow"), Is.Empty, "A loop without frames goes too.");

        body = Mixed();
        StudioBody.Remove(body, body.Parts.Count - 1);
        Assert.That(body.Count(BodyRigTrigger.Loop), Is.EqualTo(3), "The part took its loop along.");
        Assert.That(Leader(body, "Glow"), Is.EqualTo("Puff"), "It follows the same one.");
        body = Mixed();
        StudioBody.Reorder(body, _tail, 2);
        Assert.That(Leader(body, "Glow"), Is.EqualTo("Puff"), "Parts changed places.");
        body = Mixed();
        body.Animations.Insert(0, new BodyRigAnimation { Trigger = BodyRigTrigger.Talk, Frames = { Moved(_tail) } });
        body.Animations.Add(new BodyRigAnimation { Frames = { Moved(_tail) } });
        Assert.That(Check(body), Is.Null, "It is a good body.");
        Assert.That(Leader(body, "Glow"), Is.EqualTo("Puff"), "Animations were put in order.");

        // Kept as a part, and given to a body with loops of its own.
        var loose = StudioBody.Extract(Mixed(), _tail);
        Assert.That(loose.Animations.ConvertAll(loop => loop.Name), Is.EqualTo(new[] { "Sway", "Glow", "Puff" }), "The ear's stays behind.");
        Assert.That(Leader(loose, "Glow"), Is.EqualTo("Puff"), "It follows its copy.");
        body = Body();
        body.Animations.Add(Loop(_tail, "First", BodyRigWhen.Always, Moved(_tail)));
        StudioBody.Graft(body, loose, _torso);
        Assert.That(Leader(body, "Glow"), Is.EqualTo("Puff"), "And again.");
        Assert.That(body.Animations.Find(loop => loop.Name == "Sway")!.LongestWait, Is.EqualTo(300000), "Waits go along.");
        Assert.That(Check(body), Is.Null, "It is a good body.");

        // Without room for the one it follows, or without its part, it follows none.
        body = Body();
        for (var i = 0; i < BodyRigRules.MaxLoopsCap - 2; i++)
        {
            body.Animations.Add(Loop(_tail, $"Own {i}", BodyRigWhen.Always, Moved(_tail)));
        }

        StudioBody.Graft(body, StudioBody.Extract(Mixed(), _tail), _torso);
        Assert.That(body.Animations[^1].Name, Is.EqualTo("Glow"), "There is room for two.");
        Assert.That(body.Animations[^1].Follows, Is.EqualTo(-1), "The third isn't there.");
        body = Mixed();
        body.Animations[2].Follows = 0;
        Assert.That(Leader(StudioBody.Extract(body, _tail), "Glow"), Is.Empty, "The ear's loop stays behind.");

        // A copy on the same body follows what its original does: that one's copy, or else the same loop.
        StudioBody.Duplicate(body, _tail, name => name + " 2");
        Assert.That(Leader(body, "Glow 2"), Is.EqualTo("Flick"), "The ear's loop is there to follow.");
        body = Mixed();
        StudioBody.Mirror(body, _tail, name => name + " 2", BodyRigCaps.Raised);
        Assert.That(Leader(body, "Glow 2"), Is.EqualTo("Puff 2"), "It has a copy.");
        Assert.That(Leader(body, "Glow"), Is.EqualTo("Puff"), "The original stays as it was.");
        body = Mixed();
        StudioBody.Duplicate(body, _tail, name => name + " 2");
        Assert.That(body.Count(BodyRigTrigger.Loop), Is.EqualTo(BodyRigRules.MaxLoopsCap), "There is no room for the last.");
        Assert.That(Leader(body, "Glow 2"), Is.EqualTo("Puff"), "It has no copy, so the original leads.");

        // An edit clears what doesn't apply any more, and undoing it brings that back.
        var document = new StudioDocument();
        document.NewBody(Mixed(), "Body");
        document.EditBody(edited => edited.Animations.Find(loop => loop.Name == "Puff")!.When = BodyRigWhen.Button);
        Assert.That(Leader(document.Body!, "Glow"), Is.Empty, "One with a button isn't followed.");
        document.Undo();
        Assert.That(Leader(document.Body!, "Glow"), Is.EqualTo("Puff"), "It is as before.");
    }

    [Test]
    public void TidiesLoops()
    {
        var rig = Wagger();
        rig.Animations[0].Play = BodyRigPlay.Once;
        rig.Animations[0].Stays = true;
        rig.Animations[0].Frames[0].Parts.Add(new BodyRigFramePart { Part = _torso, Y = (int[]) Up.Clone() });
        Assert.That(Check(rig), Is.Null);
        Assert.That(BodyRigCodec.Encode(rig, false), Is.EqualTo(BodyRigCodec.Encode(Wagger(), false)), "What a loop can't do is dropped.");
        rig = Wagger();
        rig.Animations.Reverse();
        rig.Animations.Add(new BodyRigAnimation { Part = 4, When = BodyRigWhen.Moving, Frames = { Moved(_tail) } });
        Assert.That(Check(rig), Is.Null);
        Assert.That(rig.Animations.ConvertAll(animation => animation.Name), Is.EqualTo(new[] { "", "Wag", "Sway" }));
        Assert.That(rig.Animations[0].Part, Is.EqualTo(-1));
    }

    [Test]
    public void FindsTheLoopingParts()
    {
        var found = BodyRigLoops.Of(Wagger());
        Assert.That(found, Has.Count.EqualTo(1), "Loops of one part play on it together.");
        Assert.Multiple(() =>
        {
            Assert.That(found[0].Root, Is.EqualTo(_tail));
            Assert.That(Enumerable.Range(0, _tip + 1).Where(part => found[0].Parts[part]), Is.EqualTo(new[] { _tail, _tip }));
            Assert.That(found[0].Steps, Is.EqualTo(4));
            Assert.That(found[0].Loops.ConvertAll(loop => (loop.Number, loop.First)), Is.EqualTo(new[] { (0, 1), (1, 3) }));
            Assert.That(found[0].Travels, Is.True);
            Assert.That(found[0].Moves[0][_tip][0], Is.EqualTo(new Vector2i(0, -1)));
            Assert.That(found[0].IsChangedBy(Moved(_tail)), Is.False, "It is only carried.");
            Assert.That(found[0].IsChangedBy(Moved(_torso)), Is.False);
            Assert.That(found[0].IsChangedBy(Moved(_tip)), Is.True);
            Assert.That(found[0].IsChangedBy(new BodyRigFrame { Parts = { new BodyRigFramePart { Part = _tail, Pixels = Sheet(0, 0, 1, 1, 1) } } }), Is.True);
        });
    }

    /// <summary>Drawn one over the other, the runs at rest are the body as it was, and in a step the body in that frame.</summary>
    [Test]
    public void RunsMakeUpTheBody()
    {
        var rig = Wagger();
        // Something over the tail in its own depth, something of it over that, and a second part that loops.
        rig.Parts.Add(Block("Cloak", BodyRigKind.None, _torso, 22, 14, 6, 12, 30));
        rig.Parts.Add(Block("Bow", BodyRigKind.None, _tip, 24, 17, 4, 4, 60));
        rig.Parts.Add(Block("Ear", BodyRigKind.None, _torso, 9, 2, 3, 3, 40));
        for (var part = _tip + 1; part < rig.Parts.Count; part++)
        {
            rig.Parts[part].Depth = (BodyRigDepth[]) rig.Parts[_tail].Depth.Clone();
            rig.Parts[part].Order = new[] { part, part, part, part };
        }

        rig.Animations.Add(Loop(rig.Parts.Count - 1, "Flick", BodyRigWhen.Always, Moved(rig.Parts.Count - 1)));
        Assert.That(Check(rig), Is.Null);
        var still = rig.Clone();
        still.Animations.Clear();
        var baked = Bake(rig);
        var whole = Bake(still);
        Assert.That(whole.Slices, Is.Empty);
        Assert.That(baked.Looped, Has.Count.EqualTo(2));
        Assert.That(baked.Slices.Where(slice => slice.Depth == BodyRigDepth.Behind).Select(slice => slice.Index), Is.EqualTo(new[] { 1, 2, 3, 4, 5 }));
        Assert.That(baked.Slices.Exists(slice => slice.Depth == BodyRigDepth.Body), Is.False);

        var posed = Bake(BodyRigPose.Apply(still, rig.Animations[0].Frames[0]));
        foreach (var depth in Enum.GetValues<BodyRigDepth>())
        {
            Assert.That(Stack(baked, depth, 0, 0), Is.EqualTo(Of(whole, depth)), $"{depth}");
            // The tail is in its first step while the ear rests.
            Assert.That(Stack(baked, depth, 0, 1), Is.EqualTo(Of(posed, depth)), $"{depth}");
        }

        // Clothing and wounds are the same.
        Assert.That(baked.Maps, Is.EqualTo(whole.Maps));
        Assert.That(baked.Masks.Keys, Is.EquivalentTo(whole.Masks.Keys));
        foreach (var (part, mask) in baked.Masks)
        {
            Assert.That(mask, Is.EqualTo(whole.Masks[part]));
        }

        // Lost, the tail leaves no run of its own but the ear's.
        var present = BodyRigRules.AllPresent(rig) & ~(1UL << _tail);
        var lost = BodyRigBaker.Bake(rig, _human, present);
        Assert.That(lost.Slices.SelectMany(slice => slice.Owner).Where(owner => owner >= 0), Is.All.EqualTo(1));

        // In a frame of an animation the runs are the same, at rest only.
        var frame = Moved(_torso);
        var moving = BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig), frame);
        var known = BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig), frame, baked);
        Assert.That((known.Body, known.Behind, known.Front), Is.EqualTo((moving.Body, moving.Behind, moving.Front)), "What is known of the standing body changes nothing.");
        Assert.That(known.Maps, Is.EqualTo(moving.Maps), "Nor of its clothing.");
        Assert.That(moving.Slices.ConvertAll(slice => (slice.Depth, slice.Index)), Is.EqualTo(baked.Slices.ConvertAll(slice => (slice.Depth, slice.Index))));
        Assert.That(moving.Slices, Is.All.Matches<BodyRigSlice>(slice => slice.Sheets.Count == 1));
        Assert.That(Stack(moving, BodyRigDepth.Behind, 0, 0), Is.EqualTo(Bake(BodyRigPose.Apply(still, frame)).Behind));
    }

    /// <summary>Clothing is only cut around what a looping part shows in every step.</summary>
    [Test]
    public void ClothingIsCutAroundWhatStays()
    {
        var rig = _template.Clone();
        rig.Parts.Add(Block("Gem", BodyRigKind.None, _torso, 14, 14, 4, 4, 200));
        var gem = rig.Parts.Count - 1;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            rig.Parts[gem].Order[f] = 200;
        }

        var still = Bake(rig);
        var blink = rig.Clone();
        blink.Animations.Add(Loop(gem, "Blink", BodyRigWhen.Always, new BodyRigFrame { Parts = { new BodyRigFramePart { Part = gem, Pixels = Sheet(14, 14, 4, 4, 20) } } }));
        Assert.That(Check(blink), Is.Null);
        Assert.That(Bake(blink).Maps, Is.EqualTo(still.Maps), "Redrawn where it is, it changes nothing.");

        var rise = rig.Clone();
        rise.Animations.Add(Loop(gem, "Rise", BodyRigWhen.Always, Moved(gem)));
        var map = Bake(rise).Maps[0];
        var at = BodyRigRules.PixelIndex(Size, 0, 15, 17);
        Assert.Multiple(() =>
        {
            Assert.That(still.Maps[0][at + 3], Is.Zero, "Clothing is cut around the gem,");
            Assert.That(map[at + 3], Is.EqualTo(255), "but not where it is only at times.");
            Assert.That(map[BodyRigRules.PixelIndex(Size, 0, 15, 15) + 3], Is.Zero);
        });
    }

    private BodyRigBaked Bake(BodyRigData rig)
    {
        return BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig));
    }

    private static byte[] Of(BodyRigBaked baked, BodyRigDepth depth)
    {
        return depth switch
        {
            BodyRigDepth.Behind => baked.Behind,
            BodyRigDepth.Body => baked.Body,
            _ => baked.Front,
        };
    }

    /// <summary>The runs of a depth over one another, a looping part in a step and the others at rest.</summary>
    private static byte[] Stack(BodyRigBaked baked, BodyRigDepth depth, int looped, int step)
    {
        var sheet = (byte[]) Of(baked, depth).Clone();
        foreach (var slice in baked.Slices.Where(slice => slice.Depth == depth))
        {
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                var run = new BodyRigData();
                run.Parts.Add(new BodyRigPart { Pixels = slice.Sheets[slice.Owner[f] == looped ? step : 0] });
                BodyRigBaker.Composite(run, new List<int> { 0 }, f, sheet);
            }
        }

        return sheet;
    }

    [Test]
    public void EditsKeepTheLoopsRight()
    {
        // A loop goes with its part, wherever that is in the list.
        var rig = Wagger();
        StudioBody.Remove(rig, 0);
        Assert.That(rig.Animation(BodyRigTrigger.Loop)!.Part, Is.EqualTo(_tail - 1));
        rig = Wagger();
        StudioBody.Remove(rig, _tail);
        Assert.That(rig.Animations, Is.Empty);
        rig = Wagger();
        StudioBody.Remove(rig, _tip);
        Assert.That(rig.Count(BodyRigTrigger.Loop), Is.EqualTo(2));
        Assert.That(Check(rig), Is.Null);
        rig = Wagger();
        var to = StudioBody.Reorder(rig, _tail, 2);
        Assert.That(rig.Animation(BodyRigTrigger.Loop, 1)!.Part, Is.EqualTo(to));
        Assert.That(rig.Animation(BodyRigTrigger.Loop)!.Frames[0].Get(to)!.Y, Is.EqualTo(Up));
        Assert.That(Check(rig), Is.Null);

        // Kept as a part, the tail keeps its loops and gives them to the body it is added to.
        var loose = StudioBody.Extract(Wagger(), _tail);
        Assert.That(loose.Animations.ConvertAll(loop => loop.Part), Is.EqualTo(new[] { 0, 0 }));
        Assert.That(BodyRigRules.Validate(loose, BodyRigRules.Limits.Default with { Loose = true }), Is.Null);
        Assert.That(StudioBody.Extract(Wagger(), _tip).Animations, Is.Empty);
        rig = Wagger();
        var first = StudioBody.Graft(rig, loose, _torso);
        Assert.That(rig.Animations.ConvertAll(loop => loop.Name), Is.EqualTo(new[] { "Sway", "Wag", "Sway 2", "Wag 2" }));
        Assert.That(rig.Animation(BodyRigTrigger.Loop, 3)!.Part, Is.EqualTo(first));
        Assert.That(rig.Animation(BodyRigTrigger.Loop, 3)!.Play, Is.EqualTo(BodyRigPlay.Hold));
        Assert.That(rig.Animation(BodyRigTrigger.Loop, 3)!.Frames[0].Get(first + 1)!.Pixels, Is.EqualTo(Sheet(25, 14, 3, 3, 90)));
        Assert.That(Check(rig), Is.Null);
        StudioBody.Graft(rig, loose, _torso);
        StudioBody.Graft(rig, loose, _torso);
        Assert.That(rig.Count(BodyRigTrigger.Loop), Is.EqualTo(BodyRigRules.MaxLoopsCap), "There is room for no more.");
        Assert.That(Check(rig), Is.Null);

        // A twin does what it is the twin of does, mirrored.
        rig = Wagger();
        rig.Animations[0].Frames[0].Parts[0].X = new[] { 1, 1, 1, 1 };
        var twin = StudioBody.Mirror(rig, _tail, name => name + " twin");
        Assert.That(rig.Animation(BodyRigTrigger.Loop, 2)!.Part, Is.EqualTo(twin));
        Assert.That(rig.Animation(BodyRigTrigger.Loop, 2)!.Frames[0].Get(twin)!.X, Is.All.EqualTo(-1));
        Assert.That(Check(rig), Is.Null);

        rig = Wagger();
        StudioBody.Resize(rig, BodyRigRules.MaxCanvas);
        Assert.That(Check(rig), Is.Null);
        Assert.That(BodyRigLoops.Of(rig)[0].Moves[0][_tail][0], Is.EqualTo(new Vector2i(0, -1)));

        rig = Body();
        rig.Parts[_tail].Name = new string('x', BodyRigRules.MaxNameLength);
        Assert.That(StudioBody.AddLoop(rig, _tail, rig.Parts[_tail].Name), Is.Zero);
        Assert.That(StudioBody.AddLoop(rig, _tail, rig.Parts[_tail].Name), Is.EqualTo(1));
        Assert.That(rig.Animations[1].Name, Has.Length.EqualTo(BodyRigRules.MaxNameLength).And.EndsWith("x 2"));
        Assert.That(Check(rig), Is.Null);
    }

    /// <summary>Every client draws every step of every body it sees, so the most that a body may have must bake quickly.</summary>
    [Test]
    public void ManyStepsBakeQuickly()
    {
        var rig = Body();
        while (rig.Parts.Count < BodyRigRules.MaxPartsCap)
        {
            rig.Parts.Add(Block("More", BodyRigKind.None, _torso, 4, 4, 20, 20, 50));
            rig.Parts[^1].Depth = new[] { BodyRigDepth.Front, BodyRigDepth.Front, BodyRigDepth.Front, BodyRigDepth.Front };
        }

        StudioBody.Resize(rig, BodyRigRules.MaxCanvas);
        for (var i = 0; i < 4; i++)
        {
            var part = rig.Parts.Count - 1 - i;
            rig.Animations.Add(Loop(part, $"Loop {i}", BodyRigWhen.Always, Enumerable.Range(0, 8).Select(_ => Moved(part)).ToArray()));
        }

        Assert.That(Check(rig), Is.Null);
        Bake(rig);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Bake(rig);
        watch.Stop();
        TestContext.Out.WriteLine($"32 steps on a 64 canvas baked in {watch.ElapsedMilliseconds} ms");
        Assert.That(watch.ElapsedMilliseconds, Is.LessThan(1500));
    }

    /// <summary>A few loops whose parts lie between each other's take a layer for each part, which are only so many.</summary>
    [TestCase(3, false)]
    [TestCase(14, true)]
    public void SheetsAreLimited(int parts, bool refused)
    {
        var rig = _template.Clone();
        var roots = new int[2];
        for (var i = 0; i < parts; i++)
        {
            if (i < 2)
                roots[i] = rig.Parts.Count;

            var part = Block($"Part {i}", BodyRigKind.None, i < 2 ? _torso : roots[i % 2], 20, 18, 6, 3, 120);
            Array.Fill(part.Order, 100 + i);
            rig.Parts.Add(part);
        }

        for (var i = 0; i < 4; i++)
        {
            var root = roots[i % 2];
            rig.Animations.Add(Loop(root, $"Loop {i}", BodyRigWhen.Always, Enumerable.Range(0, 8).Select(_ => Moved(root)).ToArray()));
        }

        Assert.That(BodyRigLoops.CountSheets(rig) > BodyRigRules.MaxLoopSheets, Is.EqualTo(refused));
        Assert.That(Check(rig), Is.EqualTo(refused ? "wg-body-rig-error-loop-sheets" : null));
        var slices = BodyRigLoops.Slices(rig, BodyRigLoops.Of(rig), Enumerable.Repeat(true, rig.Parts.Count).ToArray());
        Assert.That(slices.Count(slice => slice.Index % 2 == 1), Is.EqualTo(parts));
    }
}
