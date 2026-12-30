using System;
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

    /// <summary>Moving a part in the list moves it in what draws over what, and only decoration changes depth for it.</summary>
    [Test]
    public void PlaceChangesWhatDrawsOverWhat()
    {
        var body = new BodyRigData();
        StudioBody.Add(body, 0, "Torso");
        var hair = body.Parts[StudioBody.Add(body, 0, "Hair")];
        var frills = body.Parts[StudioBody.Add(body, 0, "Frills")];
        Array.Fill(frills.Depth, BodyRigDepth.Front);

        StudioBody.Place(body, body.Parts.IndexOf(hair), body.Parts.IndexOf(frills), true);
        Assert.Multiple(() =>
        {
            Assert.That(body.Parts.IndexOf(hair), Is.GreaterThan(body.Parts.IndexOf(frills)));
            Assert.That(hair.Depth, Is.EqualTo(frills.Depth));
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                Assert.That(hair.Order[f], Is.GreaterThan(frills.Order[f]));
            }
        });

        StudioBody.Place(body, body.Parts.IndexOf(hair), body.Parts.IndexOf(frills), false);
        Assert.That(hair.Order[0], Is.LessThan(frills.Order[0]));

        StudioBody.SetKind(body, body.Parts.IndexOf(hair), BodyRigKind.Arm);
        Array.Fill(hair.Depth, BodyRigDepth.Body);
        StudioBody.Place(body, body.Parts.IndexOf(hair), body.Parts.IndexOf(frills), true);
        Assert.That(hair.Depth, Has.All.EqualTo(BodyRigDepth.Body), "A limb left the depth its clothing needs.");
    }
}
