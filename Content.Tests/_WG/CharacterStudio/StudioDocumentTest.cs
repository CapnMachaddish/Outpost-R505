using Content.Client._WG.CharacterStudio;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;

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
