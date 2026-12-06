namespace Content.Shared._WG.BodyRig;

/// <summary>
/// What human clothing is drawn for: each human base part's silhouette in the 32x32 frame, which of it shows, and
/// for every frame pixel the nearest shown pixel of each part. The same for every body, so built once.
/// </summary>
public sealed class BodyRigHuman
{
    /// <summary>The human base part states, in <see cref="BodyRigWear"/> order from Torso, as the game draws them.</summary>
    public static readonly string[] States =
    {
        "torso_m", "head_m", "r_arm", "l_arm", "r_leg", "l_leg", "l_foot", "r_foot", "l_hand", "r_hand",
    };

    /// <summary>Where the states are, under the texture root.</summary>
    public const string Rsi = "Mobs/Species/Human/parts.rsi";

    public const int Parts = 10;

    private const int Size = BodyRigRules.FrameSize;

    /// <summary>[facing][part][y * 32 + x]: the part's whole silhouette.</summary>
    public readonly bool[][][] Full;

    /// <summary>[facing][y * 32 + x]: the part drawn on top there, -1 for none.</summary>
    public readonly int[][] Shown;

    /// <summary>[facing][part]: distance to and nearest of the part's shown pixels.</summary>
    public readonly BodyRigDistance.Field[][] Near;

    /// <summary>[facing][y * 32 + x]: the part whose shown pixels are nearest, the earlier part on a tie.</summary>
    public readonly int[][] Cell;

    /// <summary>
    /// A 32x32 body made of ten parts laid out as a human's, from a species' own art. Made of the human art, every
    /// map leaves it exactly as it is.
    /// </summary>
    /// <param name="sheets">For each state in <see cref="States"/>, its 64x64 RGBA sheet of four facings.</param>
    /// <param name="skin">For each, whether it takes the wearer's skin colour; none when left out.</param>
    public static BodyRigData Template(IReadOnlyList<byte[]> sheets, IReadOnlyList<bool>? skin = null)
    {
        var roles = new[]
        {
            (BodyRigKind.Torso, BodyRigSide.Middle, -1), (BodyRigKind.Head, BodyRigSide.Middle, 0),
            (BodyRigKind.Arm, BodyRigSide.Right, 0), (BodyRigKind.Arm, BodyRigSide.Left, 0),
            (BodyRigKind.Leg, BodyRigSide.Right, 0), (BodyRigKind.Leg, BodyRigSide.Left, 0),
            (BodyRigKind.Foot, BodyRigSide.Left, 5), (BodyRigKind.Foot, BodyRigSide.Right, 4),
            (BodyRigKind.Hand, BodyRigSide.Left, 3), (BodyRigKind.Hand, BodyRigSide.Right, 2),
        };

        var rig = new BodyRigData();
        for (var p = 0; p < Parts; p++)
        {
            var (role, side, parent) = roles[p];
            var part = new BodyRigPart
            {
                Name = States[p],
                Pixels = (byte[]) sheets[p].Clone(),
                Kind = role,
                Side = side,
                Parent = parent,
                Tint = skin != null && skin[p] ? BodyRigTint.Skin : BodyRigTint.None,
            };

            part.WearAll((BodyRigWear) (p + 1));
            Array.Fill(part.Order, p);
            rig.Parts.Add(part);
        }

        return rig;
    }

    /// <param name="sheets">For each state in <see cref="States"/>, its 64x64 RGBA sheet of four facings.</param>
    public BodyRigHuman(IReadOnlyList<byte[]> sheets)
    {
        if (sheets.Count != Parts)
            throw new ArgumentException("A sheet is needed for every human part.", nameof(sheets));

        Full = new bool[BodyRigRules.Facings][][];
        Shown = new int[BodyRigRules.Facings][];
        Near = new BodyRigDistance.Field[BodyRigRules.Facings][];
        Cell = new int[BodyRigRules.Facings][];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            Full[f] = new bool[Parts][];
            Shown[f] = new int[Size * Size];
            Array.Fill(Shown[f], -1);
            for (var p = 0; p < Parts; p++)
            {
                var mask = new bool[Size * Size];
                for (var y = 0; y < Size; y++)
                {
                    for (var x = 0; x < Size; x++)
                    {
                        if (sheets[p][BodyRigRules.PixelIndex(Size, f, x, y) + 3] == 0)
                            continue;

                        mask[y * Size + x] = true;
                        Shown[f][y * Size + x] = p;
                    }
                }

                Full[f][p] = mask;
            }

            Near[f] = new BodyRigDistance.Field[Parts];
            for (var p = 0; p < Parts; p++)
            {
                var shown = new bool[Size * Size];
                for (var i = 0; i < shown.Length; i++)
                {
                    shown[i] = Shown[f][i] == p;
                }

                Near[f][p] = BodyRigDistance.Compute(shown, Size, Size);
            }

            Cell[f] = new int[Size * Size];
            for (var i = 0; i < Size * Size; i++)
            {
                var best = 0;
                for (var p = 1; p < Parts; p++)
                {
                    if (Near[f][p].Squared[i] < Near[f][best].Squared[i])
                        best = p;
                }

                Cell[f][i] = best;
            }
        }
    }
}
