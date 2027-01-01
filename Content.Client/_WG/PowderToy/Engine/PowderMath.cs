// Ported from The Powder Toy (GPL-3.0), src/Misc.cpp and Probability.cpp. See LICENSE.txt.

using System.Runtime.CompilerServices;

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>
/// The C++ standard library's maths with its overloads: float in, float out, and int in, double out. Functions whose
/// last digit depends on the platform go through double, so every platform rounds to the same float.
/// </summary>
public static class PowderMath
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Max(float a, float b) => a < b ? b : a;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Max(int a, int b) => a < b ? b : a;

    public static double Max(double a, double b) => a < b ? b : a;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Min(float a, float b) => b < a ? b : a;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Min(int a, int b) => b < a ? b : a;

    /// <summary>The larger number, ignoring NaN.</summary>
    public static float FMax(float a, float b) => a > b || float.IsNaN(b) ? a : b;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Abs(float a) => MathF.Abs(a);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Abs(int a) => a < 0 ? -a : a;

    public static double Abs(double a) => Math.Abs(a);

    public static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;

    public static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;

    public static float Sqrt(float a) => MathF.Sqrt(a);

    public static double Sqrt(double a) => Math.Sqrt(a);

    public static double Sqrt(int a) => Math.Sqrt(a);

    public static float Hypot(float a, float b) => (float) Math.Sqrt((double) a * a + (double) b * b);

    public static double Hypot(int a, int b) => HypotDouble(a, b);

    public static double HypotDouble(double a, double b) => Math.Sqrt(a * a + b * b);

    public static float Sin(float a) => (float) Math.Sin(a);

    public static float Cos(float a) => (float) Math.Cos(a);

    public static float Atan2(float a, float b) => (float) Math.Atan2(a, b);

    public static double Atan2(int a, int b) => Math.Atan2(a, b);

    public static float Pow(float a, float b) => (float) Math.Pow(a, b);

    public static double Pow(float a, int b) => Math.Pow(a, b);

    public static double Pow(double a, double b) => Math.Pow(a, b);

    public static float Exp(float a) => (float) Math.Exp(a);

    public static float Floor(float a) => MathF.Floor(a);

    /// <summary>Rounds halves away from zero.</summary>
    public static float Round(float a) => MathF.Round(a, MidpointRounding.AwayFromZero);

    /// <summary>Rounds halves away from zero.</summary>
    public static double RoundDouble(double a) => Math.Round(a, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Drops the fraction as the original does: NaN and numbers out of range become the lowest int, which is off the
    /// screen, where a plain cast would make NaN 0. Stickmen thrown about by glitches rely on it.
    /// </summary>
    public static int ToInt(double value) => value is > -2147483649.0 and < 2147483648.0 ? (int) value : int.MinValue;

    public static int Sign(float a) => a < 0 ? -1 : a > 0 ? 1 : 0;

    /// <summary>A remainder that wraps negative numbers round to the top of the range.</summary>
    public static float Remainder(float x, float y) => x % y + (x >= 0 ? 0 : y);

    /// <summary>The chance that something with chance <paramref name="p"/> happens at least once in n tries.</summary>
    public static float BinomialGte1(int n, float p) => (float) (1.0f - Math.Pow(1.0f - p, n));

    /// <summary>Converts a hue of 0 to 360 and saturation and value of 0 to 255. Higher hues leave the colour as it was.</summary>
    public static void HsvToRgb(int h, int s, int v, ref int r, ref int g, ref int b)
    {
        var hue = h / 60.0f;
        var value = v / 255.0f;
        var c = value * (s / 255.0f);
        var x = (float) (c * (1 - Math.Abs(hue % 2.0f - 1)));
        var high = (int) (c * 255.0);
        var low = (int) (x * 255.0);
        switch (hue)
        {
            case < 1:
                (r, g, b) = (high, low, 0);
                break;
            case < 2:
                (r, g, b) = (low, high, 0);
                break;
            case < 3:
                (r, g, b) = (0, high, low);
                break;
            case < 4:
                (r, g, b) = (0, low, high);
                break;
            case < 5:
                (r, g, b) = (low, 0, high);
                break;
            case < 6:
                (r, g, b) = (high, 0, low);
                break;
        }

        var m = (int) ((value - c) * 255.0);
        r += m;
        g += m;
        b += m;
    }
}

/// <summary>Draws how many times something happens in n tries, up to a small maximum.</summary>
public sealed class SmallBinomial
{
    private readonly float[] _cumulative;

    public SmallBinomial(uint n, float p, uint max)
    {
        _cumulative = new float[max];
        var term = PowderMath.Pow(1.0f - p, (float) n);
        uint numerator = 1;
        uint denominator = 1;
        var sum = 0.0f;
        for (uint k = 0; k < max; k++)
        {
            sum += term * ((float) numerator / denominator);
            _cumulative[k] = sum;
            term *= p / (1.0f - p);
            numerator *= n - k;
            denominator *= k + 1;
        }
    }

    public uint Calc(float random)
    {
        for (uint k = 0; k < _cumulative.Length; k++)
        {
            if (random < _cumulative[k])
                return k;
        }

        return (uint) _cumulative.Length;
    }
}
