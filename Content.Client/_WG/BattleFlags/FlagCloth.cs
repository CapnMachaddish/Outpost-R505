using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Map;

namespace Content.Client._WG.BattleFlags;

/// <summary>
/// One raised flag's staff and cloth. The cloth is a grid of points, its first column pinned down the staff, held in
/// the local space of the grid (or map) the flag is on, so a ship's own speed never blows a flag about inside it.
/// Each point also has a depth, towards the eye: cloth that can't shear flat buckles into depth, which is what lets a
/// limp flag fold over itself instead of hanging like a board.
/// </summary>
public sealed class FlagCloth
{
    public const int Columns = 8;
    public const int Rows = 4;
    public const int Across = Columns + 1;
    public const int Down = Rows + 1;

    /// <summary>Gravity on the cloth, in tiles per second squared.</summary>
    private const float Gravity = 9f;

    /// <summary>How hard air drags the cloth towards its own speed, per second; next to none in vacuum.</summary>
    private const float AirDrag = 4f;

    private const float VacuumDrag = 0.12f;

    /// <summary>Share of the cloth's own motion lost a second.</summary>
    private const float AirDamping = 1.2f;

    private const float VacuumDamping = 0.05f;

    /// <summary>How far a diagonal is pulled back to length each pass; under 1 lets the weave shear a little.</summary>
    private const float ShearStiffness = 0.35f;

    /// <summary>How much of the passing air's speed ripples the cloth in depth, and sways it across the flow.</summary>
    private const float Ripple = 2.6f;

    private const float Sway = 0.8f;
    private const float RippleRate = 8f;

    /// <summary>Depth of the crease a cloth is laid with; one laid dead flat has no way to start folding.</summary>
    private const float Crease = 0.03f;

    private const int ConstraintPasses = 5;
    private const float MaxStep = 1f / 90f;

    /// <summary>The cloth's points: across and up the frame, and towards the eye.</summary>
    public readonly Vector3[] Points = new Vector3[Across * Down];

    public readonly Vector3[] Previous = new Vector3[Across * Down];

    /// <summary>The grid or map the points are local to, and the matrix that takes them to the world.</summary>
    public EntityUid Frame;

    public Matrix3x2 FrameMatrix;
    public MapId MapId;

    /// <summary>The staff's foot and head, and the way that is right on screen, all local to the frame.</summary>
    public Vector2 Foot;

    public Vector2 Head;
    public Vector2 Right;

    /// <summary>How far the staff leans from upright, in radians, as its bearer moves.</summary>
    public float Lean;

    public Texture ClothTexture = default!;
    public Texture PoleTexture = default!;
    public Vector2 ClothSize;
    public Vector2 PoleSize;

    /// <summary>Whether weather reaches the flag, and when to look again.</summary>
    public bool Exposed;

    public TimeSpan NextExposureCheck;

    public float Phase;
    public bool Seen;
    public bool Laid;

    public static int Index(int column, int row) => row * Across + column;

    /// <summary>Lays the cloth out from the staff, at rest.</summary>
    public void Lay(Vector2 staff)
    {
        for (var row = 0; row < Down; row++)
        {
            var pin = Pin(staff, row);
            for (var column = 0; column < Across; column++)
            {
                var flat = pin + Right * (column * ClothSize.X / Columns);
                var depth = column == 0 ? 0f : Crease * MathF.Sin(column * 1.7f + row * 0.9f + Phase);
                var point = new Vector3(flat, depth);
                Points[Index(column, row)] = point;
                Previous[Index(column, row)] = point;
            }
        }

        Laid = true;
    }

    /// <summary>
    /// Moves the cloth on by a frame. <paramref name="staff"/> points up the staff, <paramref name="down"/> the way
    /// things fall, and <paramref name="air"/> is the wind, all local to the frame.
    /// </summary>
    public void Step(float frameTime, Vector2 staff, Vector2 down, Vector2 air, bool weightless, bool vacuum, float time)
    {
        var steps = Math.Clamp((int) MathF.Ceiling(frameTime / MaxStep), 1, 4);
        var step = MathF.Min(frameTime / steps, MaxStep * 2f);
        var drag = vacuum ? VacuumDrag : AirDrag;
        var damping = 1f - (vacuum ? VacuumDamping : AirDamping) * step;
        var gravity = weightless ? Vector3.Zero : new Vector3(down * Gravity, 0f);
        var wind = new Vector3(air, 0f);
        var acrossRest = ClothSize.X / Columns;
        var downRest = ClothSize.Y / Rows;
        var diagonalRest = MathF.Sqrt(acrossRest * acrossRest + downRest * downRest);

        for (var i = 0; i < steps; i++)
        {
            for (var row = 0; row < Down; row++)
            {
                var pinned = new Vector3(Pin(staff, row), 0f);
                Points[Index(0, row)] = pinned;
                Previous[Index(0, row)] = pinned;

                for (var column = 1; column < Across; column++)
                {
                    var index = Index(column, row);
                    var point = Points[index];
                    var moved = point - Previous[index];
                    var passing = wind - moved / step;
                    var push = gravity + passing * drag;

                    // Air over cloth ripples it towards and away from the eye and sways it a little across the
                    // flow, both more towards the free end.
                    var speed = MathF.Sqrt(passing.X * passing.X + passing.Y * passing.Y);
                    if (!vacuum && speed > 0.05f)
                    {
                        var free = column / (float) Columns;
                        var ripple = MathF.Sin(time * RippleRate - column * 1.3f + row * 0.5f + Phase);
                        var sway = MathF.Sin(time * RippleRate * 0.37f - column * 0.6f + Phase * 1.7f) * Sway * free;
                        push += new Vector3(-passing.Y * sway, passing.X * sway, ripple * speed * Ripple * free);
                    }

                    Previous[index] = point;
                    Points[index] = point + moved * damping + push * (step * step);
                }
            }

            for (var pass = 0; pass < ConstraintPasses; pass++)
            {
                for (var row = 0; row < Down; row++)
                {
                    for (var column = 1; column < Across; column++)
                    {
                        var hoist = column == 1;
                        Hold(Index(column - 1, row), Index(column, row), acrossRest, 1f, hoist);
                        if (row == 0)
                            continue;

                        Hold(Index(column, row - 1), Index(column, row), downRest, 1f, false);
                        Hold(Index(column - 1, row - 1), Index(column, row), diagonalRest, ShearStiffness, hoist);
                        Hold(Index(column - 1, row), Index(column, row - 1), diagonalRest, ShearStiffness, hoist);
                    }
                }
            }
        }
    }

    /// <summary>How squarely the cloth faces the eye at a point, and how far it tilts to the right, from its normal.</summary>
    public (float Facing, float Side) Slope(int column, int row)
    {
        var across = Points[Index(Math.Min(column + 1, Columns), row)] - Points[Index(Math.Max(column - 1, 0), row)];
        var along = Points[Index(column, Math.Min(row + 1, Rows))] - Points[Index(column, Math.Max(row - 1, 0))];
        var normal = Vector3.Cross(across, along);
        var length = normal.Length();
        if (length < 0.000001f)
            return (1f, 0f);

        normal /= length;
        var side = (normal.X * Right.X + normal.Y * Right.Y) * (normal.Z >= 0f ? 1f : -1f);
        return (MathF.Abs(normal.Z), side);
    }

    /// <summary>Where a row of the cloth is fastened to the staff.</summary>
    private Vector2 Pin(Vector2 staff, int row)
    {
        return Head - staff * (row * ClothSize.Y / Rows);
    }

    /// <summary>
    /// Pulls two points a share of the way back to their resting distance; a pinned first point doesn't give.
    /// </summary>
    private void Hold(int first, int second, float rest, float stiffness, bool firstPinned)
    {
        var delta = Points[second] - Points[first];
        var length = delta.Length();
        if (length < 0.00001f)
            return;

        var correction = delta * (stiffness * (length - rest) / length);
        if (firstPinned)
        {
            Points[second] -= correction;
            return;
        }

        Points[first] += correction * 0.5f;
        Points[second] -= correction * 0.5f;
    }
}
