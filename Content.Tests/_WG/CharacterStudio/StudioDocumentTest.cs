using Content.Client._WG.CharacterStudio;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using NUnit.Framework;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Tests._WG.CharacterStudio;

/// <summary>What the studio's undo steps keep.</summary>
[TestFixture]
[TestOf(typeof(StudioDocument))]
public sealed class StudioDocumentTest
{
    /// <summary>Renaming a body is no step, so undoing an edit of it keeps the name; another body's steps keep theirs.</summary>
    [Test]
    public void UndoKeepsTheName()
    {
        var doc = new StudioDocument();
        doc.NewBody(new BodyRigData(), "First");
        doc.NewBody(new BodyRigData(), "Second");
        doc.EditBody(body => body.FrameX++);
        doc.BodyName = "Renamed";

        doc.Undo();
        Assert.That(doc.BodyName, Is.EqualTo("Renamed"));
        doc.Undo();
        Assert.That(doc.BodyName, Is.EqualTo("First"));
        doc.Redo();
        doc.Redo();
        Assert.That(doc.BodyName, Is.EqualTo("Renamed"));
    }

    /// <summary>Taking a pose away and undoing that brings its walk back to it.</summary>
    [Test]
    public void UndoKeepsTheWalkOfAPose()
    {
        var doc = new StudioDocument();
        var body = new BodyRigData();
        StudioBody.Add(body, 0, "Torso");
        for (var i = 0; i < 2; i++)
        {
            StudioBody.AddPose(body, number => $"Pose {number}");
            body.Animations[^1].Stays = true;
        }

        StudioBody.AddFrame(body, BodyRigTrigger.Walk, -1, BodyRigData.WalkOf(1));
        doc.NewBody(body, "Body");
        doc.EditBody(edited => StudioBody.RemoveFrame(edited, BodyRigTrigger.Pose, 0));
        Assert.That(doc.Body!.Animation(BodyRigTrigger.Walk, 1), Is.Not.Null, "The second pose is the first now.");
        doc.Undo();
        Assert.That(doc.Body!.Animation(BodyRigTrigger.Walk, 2), Is.Not.Null, "It is the second again.");
        Assert.That(doc.Body!.Animation(BodyRigTrigger.Walk, 1), Is.Null, "The first has none.");
        doc.EditBody(edited => StudioBody.RemoveFrame(edited, BodyRigTrigger.Pose, 0, 1));
        Assert.That(doc.Body!.Animation(BodyRigTrigger.Walk, 2), Is.Null, "It went with its pose.");
        doc.Undo();
        Assert.That(doc.Body!.Animation(BodyRigTrigger.Walk, 2), Is.Not.Null, "Both are back.");
    }

    /// <summary>Merging two markings leaves one with both drawings, and one undo brings both back.</summary>
    [Test]
    public void MergingMarkingsIsOneStep()
    {
        var red = new Rgba32(255, 0, 0, 255);
        var blue = new Rgba32(0, 0, 255, 255);
        var (under, over) = (new CustomMarkingArt(), new CustomMarkingArt());
        under.SetPixel(0, CustomMarkingArt.South, 1, 1, red);
        under.SetPixel(0, CustomMarkingArt.South, 2, 1, red);
        under.SetGlow(0, CustomMarkingArt.South, 1, 1, true);
        under.SetGlow(0, CustomMarkingArt.South, 2, 1, true);
        over.SetPixel(0, CustomMarkingArt.South, 2, 1, blue);
        over.SetErased(CustomMarkingArt.South, 3, 1, true);
        // A still drawing goes into every frame of an animated one.
        over.AddFrame(0);

        var doc = new StudioDocument();
        var first = doc.AddMarking(new StudioMarking { Art = under });
        var second = doc.AddMarking(new StudioMarking { Art = over });
        Assert.That(under.CanMerge(over), Is.True);
        doc.MergeMarking(second, first, under.Under(over));

        Assert.That(doc.Markings, Has.Count.EqualTo(1));
        var merged = doc.Marking(first)!.Art!;
        Assert.That(merged.Frames, Is.EqualTo(2));
        Assert.That(merged.GetPixel(1, CustomMarkingArt.South, 1, 1), Is.EqualTo(red));
        Assert.That(merged.GetPixel(1, CustomMarkingArt.South, 2, 1), Is.EqualTo(blue));
        Assert.That(merged.IsGlowing(1, CustomMarkingArt.South, 1, 1), Is.True);
        Assert.That(merged.IsGlowing(1, CustomMarkingArt.South, 2, 1), Is.False);
        Assert.That(merged.IsErased(CustomMarkingArt.South, 3, 1), Is.True);

        doc.Undo();
        Assert.That(doc.Markings, Has.Count.EqualTo(2));
        Assert.That(doc.Marking(first)!.Art, Is.SameAs(under));
    }

    /// <summary>Parts hidden by index stay hidden through a step that redraws a part, but not through one that moves parts.</summary>
    [Test]
    public void UndoKeepsHiddenPartsWhileThePartsStay()
    {
        var doc = new StudioDocument();
        var body = new BodyRigData();
        StudioBody.Add(body, 0, "Torso");
        StudioBody.Add(body, 0, "Tail");
        doc.NewBody(body, "Body");

        doc.EditBody(edited => edited.Parts[1].Pixels[3] = 255);
        var drawn = doc.Body;
        doc.Undo();
        Assert.That(StudioBody.SameParts(drawn, doc.Body), Is.True);

        doc.EditBody(edited => StudioBody.Add(edited, 0, "Ear"));
        var added = doc.Body;
        doc.Undo();
        Assert.That(StudioBody.SameParts(added, doc.Body), Is.False);
        Assert.That(StudioBody.SameParts(doc.Body, null), Is.False);
    }
}
