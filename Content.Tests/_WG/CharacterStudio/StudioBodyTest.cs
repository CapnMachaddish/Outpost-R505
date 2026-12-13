using Content.Client._WG.CharacterStudio;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;

namespace Content.Tests._WG.CharacterStudio;

/// <summary>What the studio's edits of a body set by default.</summary>
[TestFixture]
[TestOf(typeof(StudioBody))]
public sealed class StudioBodyTest
{
    private const int North = 1;

    /// <summary>A tail draws over clothing from behind until told otherwise, and stops when it is no tail.</summary>
    [Test]
    public void TailDrawsOverClothingFromBehind()
    {
        var body = new BodyRigData();
        StudioBody.Add(body, 0, "Torso");
        var tail = StudioBody.Add(body, 0, "Tail");

        StudioBody.SetKind(body, tail, BodyRigKind.Tail);
        Assert.That(body.Parts[tail].Depth, Is.EqualTo(new[] { BodyRigDepth.Body, BodyRigDepth.Front, BodyRigDepth.Body, BodyRigDepth.Body }));

        StudioBody.SetKind(body, tail, BodyRigKind.None);
        Assert.That(body.Parts[tail].Depth, Has.All.EqualTo(BodyRigDepth.Body));

        body.Parts[tail].Depth[North] = BodyRigDepth.Behind;
        StudioBody.SetKind(body, tail, BodyRigKind.Tail);
        Assert.That(body.Parts[tail].Depth[North], Is.EqualTo(BodyRigDepth.Behind), "A depth set by hand stays.");
    }
}
