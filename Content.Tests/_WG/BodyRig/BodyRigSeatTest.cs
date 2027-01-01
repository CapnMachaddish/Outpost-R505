using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;

namespace Content.Tests._WG.BodyRig;

/// <summary>Which place of a body a weapon goes to, and that nobody can carry one that can't be seen.</summary>
[TestFixture]
[TestOf(typeof(BodyRigSeat))]
public sealed class BodyRigSeatTest
{
    private const int Masks = 1 << BodyRigRules.Facings;
    private const int FirstRight = 1;
    private const int SecondRight = 2;
    private const int Left = 3;

    /// <summary>A trunk with two right hands and a left one.</summary>
    private static BodyRigData Body()
    {
        var rig = new BodyRigData();
        rig.Parts.Add(new BodyRigPart { Kind = BodyRigKind.Torso, Parent = -1 });
        rig.Parts.Add(new BodyRigPart { Kind = BodyRigKind.Hand, Side = BodyRigSide.Right, Parent = 0 });
        rig.Parts.Add(new BodyRigPart { Kind = BodyRigKind.Hand, Side = BodyRigSide.Right, Parent = 0 });
        rig.Parts.Add(new BodyRigPart { Kind = BodyRigKind.Hand, Side = BodyRigSide.Left, Parent = 0 });
        return rig;
    }

    private static BodyRigAnchor Anchor(BodyRigItemKind kind, int part, int hides, int left = 4)
    {
        var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand, Part = part, Kind = kind };
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            anchor.Hides[f] = (hides >> f & 1) != 0;
            anchor.Boxes[f] = new BodyRigBox(left, 4, 2, 2, BodyRigHold.Grip);
        }

        return anchor;
    }

    private static BodyRigItemArt Art(BodyRigSide? only)
    {
        return new BodyRigItemArt(-Vector2.One, Vector2.One, new List<Vector2> { Vector2.Zero }, Vector2.Zero, OnlyHand: only);
    }

    private static readonly bool[] All = { true, true, true, true };

    /// <summary>
    /// Whatever the place for both hands, the one for one hand, that for all items and a frame hide, and whichever facings
    /// show a single hand on it: a weapon is seen from some side.
    /// </summary>
    [Test]
    public void WeaponsAreSeenFromSomeSide()
    {
        var random = new Random(4);
        for (var both = 0; both < Masks; both++)
        {
            for (var one = 0; one < Masks; one++)
            {
                for (var all = 0; all < Masks; all++)
                {
                    var rig = Body();
                    rig.Anchors.Add(Anchor(BodyRigItemKind.WieldedWeapon, FirstRight, both));
                    rig.Anchors.Add(Anchor(BodyRigItemKind.LongWeapon, FirstRight, one));
                    rig.Anchors.Add(Anchor(BodyRigItemKind.Any, FirstRight, all));
                    var frame = new BodyRigFrame();
                    foreach (var kind in new[] { BodyRigItemKind.WieldedWeapon, BodyRigItemKind.LongWeapon, BodyRigItemKind.Any })
                    {
                        var change = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand, Part = FirstRight, Kind = kind };
                        for (var f = 0; f < BodyRigRules.Facings; f++)
                        {
                            (change.Hides[f], change.Shows[f]) = (random.Next(3) == 0, random.Next(3) == 0);
                        }

                        frame.Anchors.Add(change);
                    }

                    var single = random.Next(Masks);
                    foreach (var shown in new[] { null, frame })
                    {
                        foreach (var kind in new[] { BodyRigItemKind.WieldedWeapon, BodyRigItemKind.LongWeapon })
                        {
                            var seen = Enumerable.Range(0, BodyRigRules.Facings).Count(f => !BodyRigSeat.Of(
                                new BodyRigStance(rig, All, f, shown),
                                rig.AnchorFor(BodyRigAnchorSlot.Hand, FirstRight, kind)!,
                                kind,
                                BodyRigItemKind.LongWeapon,
                                _ => Art((single >> f & 1) != 0 ? BodyRigSide.Right : null)).Place.Hidden);
                            Assert.That(seen, Is.GreaterThan(0), $"{kind}: {both} {one} {all} {single}, in a frame: {shown != null}");
                        }
                    }
                }
            }
        }
    }

    /// <summary>A place that only weapons have can't hide them where everything else held there shows, which would tell nobody.</summary>
    [Test]
    [TestCase(BodyRigItemKind.LongWeapon)]
    [TestCase(BodyRigItemKind.ShortWeapon)]
    [TestCase(BodyRigItemKind.WieldedWeapon)]
    public void WeaponsAreHiddenWithTheRest(BodyRigItemKind kind)
    {
        const int hides = 0b0111;
        const int others = 0b0001;
        var rig = Body();
        rig.Anchors.Add(Anchor(kind, FirstRight, hides));
        string Hidden() => string.Concat(Enumerable.Range(0, BodyRigRules.Facings).Select(f =>
            BodyRigSeat.Of(new BodyRigStance(rig, All, f), rig.Anchors[0], kind, art: _ => Art(null)).Place.Hidden ? 'x' : '.'));
        Assert.That(Hidden(), Is.EqualTo("...."), "Nothing else is hidden.");
        rig.Anchors.Add(Anchor(BodyRigItemKind.Any, FirstRight, others));
        Assert.That(Hidden(), Is.EqualTo("x..."), "With the rest it is.");
        rig.Anchors[0].Kind = BodyRigItemKind.Any;
        rig.Anchors.RemoveAt(1);
        Assert.That(BodyRigSeat.Of(new BodyRigStance(rig, All, 1), rig.Anchors[0], BodyRigItemKind.Any).Place.Hidden, Is.True, "What is for all items hides as ever.");
    }

    /// <summary>One with a single hand on it stays at the place for both hands in a facing where that has no box.</summary>
    [Test]
    public void PlacesWithoutABoxAreKept()
    {
        const int free = 1;
        var rig = Body();
        rig.Anchors.Add(Anchor(BodyRigItemKind.WieldedWeapon, FirstRight, 0, 20));
        rig.Anchors.Add(Anchor(BodyRigItemKind.LongWeapon, FirstRight, 0));
        rig.Anchors[0].Boxes[free] = default;
        rig.Anchors[0].X[free] = 7;
        BodyRigSeat Seat(int facing) => BodyRigSeat.Of(new BodyRigStance(rig, All, facing), rig.Anchors[0], BodyRigItemKind.WieldedWeapon,
            BodyRigItemKind.LongWeapon, _ => Art(BodyRigSide.Right));
        Assert.That(Seat(0).Anchor.Kind, Is.EqualTo(BodyRigItemKind.LongWeapon), "With a box it is held by the one hand.");
        Assert.That(Seat(free).Anchor.Kind, Is.EqualTo(BodyRigItemKind.WieldedWeapon), "Without one it is where it is put.");
        Assert.That(Seat(free).Place.Move.X, Is.EqualTo(7), "And moved as that says.");
    }

    /// <summary>A weapon with one hand on it goes to the place of the hand that has it, or else of one there is.</summary>
    [Test]
    public void SingleHandsAreTheHoldersOwn()
    {
        var rig = Body();
        foreach (var (part, left) in new[] { (FirstRight, 1), (SecondRight, 2), (Left, 3) })
        {
            rig.Anchors.Add(Anchor(BodyRigItemKind.WieldedWeapon, part, 0, 20));
            rig.Anchors.Add(Anchor(BodyRigItemKind.Any, part, 0, left));
        }

        int By(int part, BodyRigSide only, bool[] showing) => BodyRigSeat.Of(new BodyRigStance(rig, showing, 0),
            rig.AnchorFor(BodyRigAnchorSlot.Hand, part, BodyRigItemKind.WieldedWeapon)!, BodyRigItemKind.WieldedWeapon, art: _ => Art(only)).Carrier;
        Assert.That(By(SecondRight, BodyRigSide.Right, All), Is.EqualTo(SecondRight), "The hand that has it is on that side.");
        Assert.That(By(FirstRight, BodyRigSide.Right, All), Is.EqualTo(FirstRight), "So is this one.");
        Assert.That(By(SecondRight, BodyRigSide.Left, All), Is.EqualTo(Left), "The other side's.");
        Assert.That(By(Left, BodyRigSide.Right, All), Is.EqualTo(FirstRight), "The first there.");
        Assert.That(By(Left, BodyRigSide.Right, new[] { true, false, true, true }), Is.EqualTo(SecondRight), "One that is lost holds nothing.");
        Assert.That(By(SecondRight, BodyRigSide.Left, new[] { true, true, true, false }), Is.EqualTo(SecondRight), "Without any it stays between.");
    }
}
