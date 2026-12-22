using Content.Client._WG.CharacterStudio;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.CharacterStudio;

/// <summary>Merging a part into the one it is attached to.</summary>
[TestFixture]
[TestOf(typeof(StudioBody))]
public sealed class StudioBodyMergeTest
{
    /// <summary>A merged decoration is drawn on its parent, in the frames that move it too, and what hung from it stays.</summary>
    [Test]
    public void MergeDrawsOntoTheParent()
    {
        var body = new BodyRigData();
        var torso = StudioBody.Add(body, 0, "Torso");
        var patch = StudioBody.Add(body, torso, "Patch");
        var ear = StudioBody.Add(body, patch, "Ear");
        Draw(body.Parts[torso], 5, 255, 255, 255);
        Draw(body.Parts[patch], 6, 0, 0, 255);
        body.Parts[torso].Tint = BodyRigTint.Skin;
        body.Parts[patch].Tint = BodyRigTint.None;
        StudioBody.AddFrame(body, BodyRigTrigger.Walk, -1);
        body.Frames(BodyRigTrigger.Walk)![0].Ensure(patch).X[0] = 1;

        Assert.That(StudioBody.CanMerge(body, torso), Is.False, "The torso is no decoration.");
        Assert.That(StudioBody.CanMerge(body, patch), Is.True);
        Assert.That(StudioBody.MergeFixesColours(body, patch), Is.True);
        Assert.That(StudioBody.MergeMovesDepth(body, patch), Is.False);
        body.Parts[patch].Depth[0] = BodyRigDepth.Front;
        Assert.That(StudioBody.MergeMovesDepth(body, patch), Is.True);
        body.Parts[patch].Depth[0] = body.Parts[torso].Depth[0];
        Assert.That(StudioBody.Merge(body, patch, Color.Red, Color.White), Is.EqualTo(torso));

        Assert.That(body.Parts, Has.Count.EqualTo(2));
        Assert.That(body.Parts[ear - 1].Parent, Is.EqualTo(torso));
        Assert.That(body.Parts[torso].Tint, Is.EqualTo(BodyRigTint.None));
        Assert.That(Pixel(body.Parts[torso].Pixels, 5), Is.EqualTo((255, 0, 0, 255)), "The skin's colour is kept in the art.");
        Assert.That(Pixel(body.Parts[torso].Pixels, 6), Is.EqualTo((0, 0, 255, 255)));

        var moved = body.Frames(BodyRigTrigger.Walk)![0].Get(torso)?.Pixels;
        Assert.That(moved, Is.Not.Null);
        Assert.That(Pixel(moved!, 5), Is.EqualTo((255, 0, 0, 255)));
        Assert.That(Pixel(moved!, 6), Is.EqualTo((0, 0, 0, 0)));
        Assert.That(Pixel(moved!, 7), Is.EqualTo((0, 0, 255, 255)));
    }

    /// <summary>Draws one pixel of a part's front, at a column of the tenth row.</summary>
    private static void Draw(BodyRigPart part, int x, byte r, byte g, byte b)
    {
        var at = BodyRigRules.PixelIndex(BodyRigRules.FrameSize, 0, x, 10);
        (part.Pixels[at], part.Pixels[at + 1], part.Pixels[at + 2], part.Pixels[at + 3]) = (r, g, b, 255);
    }

    private static (int, int, int, int) Pixel(byte[] sheet, int x)
    {
        var at = BodyRigRules.PixelIndex(BodyRigRules.FrameSize, 0, x, 10);
        return (sheet[at], sheet[at + 1], sheet[at + 2], sheet[at + 3]);
    }
}
