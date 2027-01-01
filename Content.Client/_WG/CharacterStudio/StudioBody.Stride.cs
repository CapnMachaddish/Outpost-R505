using System.Linq;
using System.Numerics;
using Content.Shared._WG.BodyRig;

namespace Content.Client._WG.CharacterStudio;

// How far a body has to go in a round of its walk for its feet not to slide, and where they are meanwhile.
public static partial class StudioBody
{
    /// <summary>The rows of a foot, from its lowest pixel up, that say where it is.</summary>
    private const int SoleRows = 2;

    /// <summary>How far above its lowest place a foot may be and still stand, in pixels.</summary>
    private const int Lifted = 1;

    /// <summary>The facings a walk is seen from the side in, and which way is forward there.</summary>
    private static readonly (int Facing, int Forward)[] Sides = { (2, 1), (3, -1) };

    /// <summary>The facings that don't show how high a foot is: there it stands while it does from either side.</summary>
    private static readonly int[] Ends = { 0, 1 };

    /// <summary>The stride of a walk by how far the feet that stand on the ground go back in it, from the sides; null when none does.</summary>
    public static int? SuggestStride(BodyRigData body, BodyRigAnimation walk)
    {
        return StepsOf(body, walk).Stride;
    }

    /// <summary>Finds the feet of a body in the frames of a walk.</summary>
    public static StudioSteps StepsOf(BodyRigData body, BodyRigAnimation walk)
    {
        var posed = walk.Frames.ConvertAll(frame => BodyRigPose.Apply(body, frame));
        var feet = FeetOf(body);
        var soles = feet.ConvertAll(foot => posed.ConvertAll(frame => SolesOf(frame, foot)));
        var down = feet.ConvertAll(_ => posed.ConvertAll(_ => new bool[BodyRigRules.Facings]));
        var back = 0f;
        var time = 0;
        foreach (var (facing, forward) in Sides)
        {
            for (var i = 0; i < posed.Count; i++)
            {
                var next = (i + 1) % posed.Count;
                var steps = new List<float>();
                for (var foot = 0; foot < feet.Count; foot++)
                {
                    var ground = soles[foot].Max(sole => sole[facing]?.Bottom ?? 0) - Lifted;
                    // One that goes forward is on its way through the air, however low.
                    if (soles[foot][i][facing] is not { } here || soles[foot][next][facing] is not { } there
                        || here.Bottom < ground || there.Bottom < ground || (here.X - there.X) * forward <= 0)
                    {
                        continue;
                    }

                    steps.Add((here.X - there.X) * forward);
                    foreach (var frame in new[] { i, next })
                    {
                        down[foot][frame][facing] = true;
                        foreach (var end in Ends)
                        {
                            down[foot][frame][end] = true;
                        }
                    }
                }

                if (steps.Count == 0)
                    continue;

                back += steps.Average();
                time += walk.Frames[i].Time;
            }
        }

        // The body goes on while no foot stands, too.
        int? stride = time > 0 ? Math.Clamp((int) MathF.Round(back * walk.Length / time), 1, BodyRigRules.MaxStride) : null;
        return new StudioSteps(stride, soles, down);
    }

    /// <summary>The box around where a body stands on its feet, over all facings, in pixels of its canvas; null for one without any.</summary>
    public static Box2? Footing(BodyRigData body)
    {
        Box2? footing = null;
        foreach (var sole in FeetOf(body).SelectMany(foot => SolesOf(body, foot)))
        {
            if (sole is not { } at)
                continue;

            var foot = Box2.CenteredAround(new Vector2(at.X, at.Bottom) + new Vector2(0.5f), Vector2.One);
            footing = footing?.Union(foot) ?? foot;
        }

        return footing;
    }

    /// <summary>The parts a body stands on: the last of each leg.</summary>
    private static List<int> FeetOf(BodyRigData body)
    {
        return Enumerable.Range(0, body.Parts.Count).Where(part => IsLeg(body.Parts[part]) && !body.Parts.Exists(other => other.Parent == part && IsLeg(other))).ToList();
    }

    private static bool IsLeg(BodyRigPart part)
    {
        return part.Kind is BodyRigKind.Leg or BodyRigKind.Foot || (part.Abilities & BodyRigAbility.Moves) != 0;
    }

    private static (float X, int Bottom)?[] SolesOf(BodyRigData body, int part)
    {
        var soles = new (float, int)?[BodyRigRules.Facings];
        for (var f = 0; f < soles.Length; f++)
        {
            soles[f] = Sole(body, part, f);
        }

        return soles;
    }

    /// <summary>Where the lowest pixels of a part are in a facing; null when nothing of it shows.</summary>
    private static (float X, int Bottom)? Sole(BodyRigData body, int part, int facing)
    {
        var pixels = body.Parts[part].Pixels;
        var bottom = -1;
        var found = new List<int>();
        for (var y = body.Canvas - 1; y >= 0 && (bottom < 0 || y > bottom - SoleRows); y--)
        {
            for (var x = 0; x < body.Canvas; x++)
            {
                if (pixels[BodyRigRules.PixelIndex(body.Canvas, facing, x, y) + 3] < BodyRigRules.SolidAlpha)
                    continue;

                bottom = Math.Max(bottom, y);
                found.Add(x);
            }
        }

        return bottom < 0 ? null : ((float) found.Average(), bottom);
    }
}

/// <summary>The feet of a body in the frames of a walk.</summary>
/// <param name="Stride">The stride they stand still with, or null when none stands on the ground.</param>
/// <param name="Soles">Where each foot's sole is, by foot, frame and facing.</param>
/// <param name="Down">Whether each foot stands on the ground, by foot, frame and facing.</param>
public sealed record StudioSteps(int? Stride, List<List<(float X, int Bottom)?[]>> Soles, List<List<bool[]>> Down)
{
    public int Feet => Down.Count;

    /// <summary>Where a foot stands on the canvas in a frame and a facing; null while it is in the air or out of sight.</summary>
    public Vector2? StandsAt(int foot, int frame, int facing)
    {
        return Down[foot][frame][facing] && Soles[foot][frame][facing] is { } sole ? new Vector2(sole.X, sole.Bottom) + new Vector2(0.5f) : null;
    }
}
