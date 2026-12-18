using System.Collections.Generic;
using System.Numerics;
using Content.Shared._WG.TitleScreen;

namespace Content.Client._WG.TitleScreen;

/// <summary>How to draw one letter now. Left at its defaults, the letter is at rest.</summary>
public struct WGLetterPose
{
    /// <summary>How far it has moved, in the art's pixels.</summary>
    public Vector2 Offset;

    /// <summary>How much brighter it is, up to 1, and how faded, up to 1 for gone.</summary>
    public float Light;
    public float Fade;

    /// <summary>A colour in place of its own.</summary>
    public Color? Colour;

    /// <summary>Its turn in radians, clockwise, about a point in the letter.</summary>
    public float Turn;
    public Vector2 Pivot;

    /// <summary>How much narrower it is: 0 its full width, 1 edge on, 2 mirrored.</summary>
    public float Narrow;

    /// <summary>The share of its height hidden, from the top and bottom in.</summary>
    public float Cut;

    /// <summary>Another letter's shape in its place.</summary>
    public int? Glyph;

    /// <summary>Whether its pixels move on their own, by <see cref="WGLetterPlay.Shift"/>.</summary>
    public bool Loose;

    /// <summary>Whether it passes in front of the others.</summary>
    public bool Front;

    /// <summary>Whether it is only moved, so it can be drawn a row at a time.</summary>
    public readonly bool Plain => Turn == 0f && Narrow == 0f && Cut == 0f && Glyph == null && !Loose;

    /// <summary>Where a point of a letter <paramref name="width"/> wide ends up.</summary>
    public readonly Vector2 Place(Vector2 point, float width)
    {
        if (Narrow != 0f)
            point.X = width / 2f + (point.X - width / 2f) * (1f - Narrow);

        if (Turn != 0f)
        {
            var (sin, cos) = (MathF.Sin(Turn), MathF.Cos(Turn));
            var from = point - Pivot;
            point = Pivot + new Vector2(from.X * cos - from.Y * sin, from.X * sin + from.Y * cos);
        }

        return point + Offset;
    }
}

/// <summary>A stray pixel in the air, such as a spark.</summary>
public readonly record struct WGLetterSpeck(Vector2 At, Color Colour);

/// <summary>One of the title's reactions as it plays: what each letter does after a click, without drawing it.</summary>
/// <remarks>Distances are in the art's pixels from the top left of the word, and times in seconds.</remarks>
public abstract class WGLetterPlay
{
    /// <summary>Long enough ago that nothing is left of it.</summary>
    private const float LongAgo = -100f;

    private readonly List<Bit> _bits = new();
    private readonly List<(float Due, float X, Color Colour)> _glints = new();
    private float _until;

    protected readonly float[] PressedAt = new float[WGWordmarkLetters.Count];

    /// <summary>A roll between 0 and 1.</summary>
    protected readonly Func<float> Roll;

    /// <summary>Seconds this has run, and how long the last step was.</summary>
    protected float Now { get; private set; }
    protected float Step { get; private set; }

    /// <summary>How far below the top of the letters the neon rule lies.</summary>
    public float Floor = 19f;

    /// <summary>Which reaction this is.</summary>
    public abstract WGLetterReaction Reaction { get; }

    /// <summary>Stray pixels to draw over the letters.</summary>
    public readonly List<WGLetterSpeck> Specks = new();

    /// <summary>Light to run along the neon rule from a point along the word.</summary>
    public event Action<float, Color>? OnGlint;

    /// <summary>A letter's note to play.</summary>
    public event Action<int>? OnNote;

    /// <summary>Whether everything has come to a stop; a letter may still be left out of place.</summary>
    public bool Resting => Now >= _until && _bits.Count == 0 && _glints.Count == 0;

    protected WGLetterPlay(Func<float> roll)
    {
        Roll = roll;
        for (var i = 0; i < PressedAt.Length; i++)
            PressedAt[i] = LongAgo;
    }

    /// <summary>The play of a reaction, with nothing pressed yet.</summary>
    public static WGLetterPlay Create(WGLetterReaction reaction, Func<float> roll)
    {
        return reaction switch
        {
            WGLetterReaction.Hop => new WGHopPlay(roll),
            WGLetterReaction.DeadTube => new WGDeadTubePlay(roll),
            WGLetterReaction.ColourSwap => new WGColourSwapPlay(roll),
            WGLetterReaction.KnockedLoose => new WGKnockedLoosePlay(roll),
            WGLetterReaction.Sparks => new WGSparksPlay(roll),
            WGLetterReaction.EightKeys => new WGEightKeysPlay(roll),
            WGLetterReaction.Relay => new WGRelayPlay(roll),
            WGLetterReaction.SplitFlap => new WGSplitFlapPlay(roll),
            WGLetterReaction.GagEach => new WGGagEachPlay(roll),
            _ => new WGPixelScatterPlay(roll),
        };
    }

    /// <summary>A letter was clicked.</summary>
    public abstract void Press(int letter);

    /// <summary>How a letter stands now.</summary>
    public abstract WGLetterPose Pose(int letter);

    /// <summary>How far one pixel of a loose letter has strayed.</summary>
    public virtual Vector2 Shift(int letter, int x, int y) => Vector2.Zero;

    /// <summary>The clicks that show this off from a letter and leave every letter as it was: when, and which.</summary>
    public virtual IEnumerable<(float At, int Letter)> Show(int letter)
    {
        yield return (0f, letter);
    }

    /// <summary>Anything that happens as time passes.</summary>
    protected virtual void OnAdvance()
    {
    }

    /// <summary>Moves everything on.</summary>
    public void Advance(float seconds)
    {
        Step = seconds;
        Now += seconds;
        Specks.Clear();

        for (var i = _glints.Count - 1; i >= 0; i--)
        {
            if (_glints[i].Due > Now)
                continue;
            OnGlint?.Invoke(_glints[i].X, _glints[i].Colour);
            _glints.RemoveAt(i);
        }

        for (var i = _bits.Count - 1; i >= 0; i--)
        {
            var bit = _bits[i];
            bit.Age += seconds;
            if (bit.Age >= bit.Life)
            {
                _bits.RemoveAt(i);
                continue;
            }

            bit.Speed.Y += bit.Gravity * seconds;
            bit.At += bit.Speed * seconds;
            if (bit.Bounces && bit.At.Y > Floor - 1f && bit.Speed.Y > 0f)
            {
                bit.At.Y = Floor - 1f;
                if (bit.Speed.Y > 30f && Roll() < 0.35f)
                    OnGlint?.Invoke(bit.At.X, bit.Colour);
                bit.Speed.Y *= -0.42f;
            }

            _bits[i] = bit;
            Specks.Add(new WGLetterSpeck(bit.At, Color.InterpolateBetween(bit.Colour, Color.White, 0.35f).WithAlpha(1f - bit.Age / bit.Life)));
        }

        OnAdvance();
    }

    /// <summary>Seconds since a letter was clicked; negative while that is still to come.</summary>
    protected float Age(int letter) => Now - PressedAt[letter];

    /// <summary>Whether a letter passed a moment after its click in the last step.</summary>
    protected bool Passed(int letter, float moment) => Age(letter) >= moment && Age(letter) - Step < moment;

    /// <summary>Starts a letter's reaction after a delay, and keeps this from resting until it is over.</summary>
    protected void Start(int letter, float length, float delay = 0f)
    {
        PressedAt[letter] = Now + delay;
        _until = MathF.Max(_until, Now + delay + length);
    }

    protected void Glint(float x, Color colour, float delay = 0f) => _glints.Add((Now + delay, x, colour));

    protected void Note(int letter) => OnNote?.Invoke(letter);

    /// <summary>Throws a pixel into the air.</summary>
    protected void Throw(Vector2 at, Vector2 speed, Color colour, float life, float gravity, bool bounces)
    {
        _bits.Add(new Bit { At = at, Speed = speed, Colour = colour, Life = life, Gravity = gravity, Bounces = bounces });
    }

    /// <summary>Up and back down over 0 to 1, and nothing outside it.</summary>
    protected static float Bump(float t) => t is > 0f and < 1f ? MathF.Sin(MathF.PI * t) : 0f;

    /// <summary>0 to 1, slow at both ends.</summary>
    protected static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>1 at the click, falling straight to 0 after <paramref name="seconds"/>; 0 before it.</summary>
    protected static float Fall(float age, float seconds) => age >= 0f && age < seconds ? 1f - age / seconds : 0f;

    private struct Bit
    {
        public Vector2 At;
        public Vector2 Speed;
        public Color Colour;
        public float Age;
        public float Life;
        public float Gravity;
        public bool Bounces;
    }
}
