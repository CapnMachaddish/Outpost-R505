using Robust.Shared.Serialization;

namespace Content.Shared._WG.BodyRig;

/// <summary>
/// The sides of garments a part takes its cloth from, for each of <see cref="BodyRigRules.WarpedSlots"/> and facing. On a
/// trunk that lies down, the front of a vest can go along the back while the uniform under it is worn as it is. In a frame,
/// what takes the place of the standing body's.
/// </summary>
[Serializable, NetSerializable]
public sealed class BodyRigClothSides
{
    /// <summary>The facing whose cloth it is, plus one; 0 for the facing's own, or in a frame for what the standing body has.</summary>
    public int[] From = new int[BodyRigRules.WarpedSlots.Length * BodyRigRules.Facings];

    /// <summary>How many quarters that cloth is turned clockwise.</summary>
    public int[] Turn = new int[BodyRigRules.WarpedSlots.Length * BodyRigRules.Facings];

    /// <summary>Whether that cloth is in shadow, as on a limb seen behind another.</summary>
    public bool[] Dark = new bool[BodyRigRules.WarpedSlots.Length * BodyRigRules.Facings];

    /// <summary>Where a slot's facing is in each.</summary>
    public static int Index(int slot, int facing)
    {
        return slot * BodyRigRules.Facings + facing;
    }

    public bool IsEmpty => Array.TrueForAll(From, from => from == 0) && Array.TrueForAll(Turn, turn => turn == 0) && Array.TrueForAll(Dark, dark => !dark);

    /// <summary>Whether a slot has any cloth of its own here.</summary>
    public bool Has(int slot)
    {
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (From[Index(slot, f)] != 0 || Turn[Index(slot, f)] != 0 || Dark[Index(slot, f)])
                return true;
        }

        return false;
    }

    /// <summary>The facing a slot's cloth is from in a facing, and its quarters.</summary>
    public (int From, int Turn) Of(int slot, int facing)
    {
        var at = Index(slot, facing);
        return (From[at] > 0 ? From[at] - 1 : facing, Turn[at]);
    }

    /// <param name="from">As in <see cref="From"/>.</param>
    public void Set(int slot, int facing, int from, int turn)
    {
        (From[Index(slot, facing)], Turn[Index(slot, facing)]) = (from, turn);
    }

    /// <summary>The same with what a frame says instead where it says anything.</summary>
    public BodyRigClothSides With(BodyRigClothSides over)
    {
        var both = Clone();
        for (var i = 0; i < From.Length; i++)
        {
            if (over.From[i] != 0)
                (both.From[i], both.Turn[i], both.Dark[i]) = (over.From[i], over.Turn[i], over.Dark[i]);
        }

        return both;
    }

    /// <summary>Flips it left to right, with east and west swapped.</summary>
    public void Mirror()
    {
        var was = Clone();
        for (var s = 0; s < BodyRigRules.WarpedSlots.Length; s++)
        {
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                // The facings that swap are numbered from 1 here, as views are.
                var at = Index(s, BodyRigAnchor.OtherSide(f + 1) - 1);
                Set(s, f, BodyRigAnchor.OtherSide(was.From[at]), (4 - was.Turn[at]) % 4);
                Dark[Index(s, f)] = was.Dark[at];
            }
        }
    }

    public bool IsValid()
    {
        var length = BodyRigRules.WarpedSlots.Length * BodyRigRules.Facings;
        return From?.Length == length && Turn?.Length == length && Dark?.Length == length
               && Array.TrueForAll(From, from => from is >= 0 and <= BodyRigRules.Facings)
               && Array.TrueForAll(Turn, turn => turn is >= 0 and < 4);
    }

    public BodyRigClothSides Clone()
    {
        return new BodyRigClothSides { From = (int[]) From.Clone(), Turn = (int[]) Turn.Clone(), Dark = (bool[]) Dark.Clone() };
    }
}
