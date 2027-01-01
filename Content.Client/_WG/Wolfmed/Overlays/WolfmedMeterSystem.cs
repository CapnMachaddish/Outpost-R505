using Content.Shared._WG.Wolfmed.Consciousness;
using Robust.Client.Graphics;
using Robust.Shared.Graphics;
using Robust.Shared.Timing;
using SixLabors.ImageSharp.PixelFormats;
using Image = SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>;

namespace Content.Client._WG.Wolfmed.Overlays;

/// <summary>Shares a pixel-aligned meter between equipped HUDs and crew consoles.</summary>
public sealed partial class WolfmedMeterSystem : EntitySystem
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<(WolfmedCondition, int, bool), OwnedTexture> _textures = new();

    public override void Shutdown()
    {
        foreach (var texture in _textures.Values)
            texture.Dispose();

        _textures.Clear();
        base.Shutdown();
    }

    /// <summary>Quantize to native pixels. Timed states pulse their side lights without hiding the symbol.</summary>
    public Texture Meter(WolfmedReading reading, bool animate = false)
    {
        var fill = WolfmedMeter.Fill(reading.Reserve);
        var pulse = animate && WolfmedMeter.Timed(reading.Condition) && _timing.RealTime.Milliseconds < 500;
        var key = (reading.Condition, fill, pulse);
        if (_textures.TryGetValue(key, out var texture))
            return texture;

        using var image = WolfmedMeter.Render(reading.Condition, fill, pulse);
        texture = _clyde.LoadTextureFromImage(image, $"wolfmed-{reading.Condition}-{fill}-{pulse}",
            new TextureLoadParameters { SampleParameters = new TextureSampleParameters { Filter = false }, Srgb = true });
        _textures.Add(key, texture);
        return texture;
    }
}

/// <summary>Four groups of four pixels for reserve, or a centered condition badge at zero.</summary>
public static class WolfmedMeter
{
    public const int Width = 30;
    public const int Height = 9;
    private static readonly Rgba32 Ink = new(15, 20, 32);
    private static readonly Rgba32 White = new(255, 255, 255);

    /// <summary>Keep the last point of reserve visible until the patient goes down.</summary>
    public static int Fill(byte reserve) => reserve == 0 ? 0 : Math.Clamp((int) MathF.Round(reserve * 0.16f), 1, 16);

    /// <summary>Show pulses only where recovery is expected.</summary>
    public static bool Timed(WolfmedCondition state) =>
        state is WolfmedCondition.KnockedOut or WolfmedCondition.Rebooting;

    /// <summary>Draw a five-pixel mark inside a dark, chamfered badge.</summary>
    public static Image Render(WolfmedCondition state, int fill, bool pulse)
    {
        var (accent, mark) = state switch
        {
            WolfmedCondition.Functional => (new Rgba32(73, 223, 153), "...../....#/...#./#.#../.#..."),
            WolfmedCondition.Wounded => (new Rgba32(255, 214, 81), ".#.#./#####/#####/.###./..#.."),
            WolfmedCondition.Severe => (new Rgba32(255, 146, 50), ".###./.###./..#../...../..#.."),
            WolfmedCondition.Downed => (new Rgba32(255, 169, 54), "..#../..#../#.#.#/.###./..#.."),
            WolfmedCondition.KnockedOut => (new Rgba32(112, 190, 255), "#####/...#./..#../.#.../#####"),
            WolfmedCondition.Incapacitated => (new Rgba32(255, 64, 87), "..#../..#../#####/..#../..#.."),
            WolfmedCondition.Dying => (new Rgba32(219, 118, 255), "...../...../#####/...../....."),
            WolfmedCondition.Rebooting => (new Rgba32(52, 235, 248), "...#./..##./#####/.##../.#..."),
            WolfmedCondition.Offline => (new Rgba32(255, 76, 80), "..#../#.#.#/#.#.#/#...#/.###."),
            WolfmedCondition.Dead => (new Rgba32(177, 184, 199), ".###./#####/#.#.#/#####/.#.#."),
            _ => throw new ArgumentOutOfRangeException(nameof(state)),
        };

        var image = new Image(Width, Height);
        var dark = new Rgba32((byte) (accent.R / 4), (byte) (accent.G / 4), (byte) (accent.B / 4));
        var left = fill == 0 ? 10 : 0;
        for (var y = 0; y < Height; y++)
        for (var x = 0; x < Height; x++)
        {
            var edge = Math.Min(Math.Min(x, 8 - x), Math.Min(y, 8 - y));
            if (edge == 0 && (x is 0 or 8) && (y is 0 or 8))
                continue;

            var color = edge switch { 0 => Ink, 1 => accent, _ => dark };
            if (edge >= 2 && mark[(y - 2) * 6 + x - 2] == '#')
                color = White;
            image[left + x, y] = color;
        }

        if (fill == 0)
        {
            // Moving lights indicate a timed recovery. Solid rails indicate a persistent condition.
            for (var i = 0; i < 7; i++)
            {
                var lit = !Timed(state) || (i / 2 % 2 == 0) == pulse;
                var a = left - 1 - i;
                var b = left + 9 + i;
                image[a, 3] = image[a, 5] = image[b, 3] = image[b, 5] = Ink;
                image[a, 4] = image[b, 4] = lit ? accent : dark;
            }

            return image;
        }

        for (var x = 9; x < Width; x++)
        for (var y = 2; y <= 6; y++)
        {
            var col = x - 10;
            var separator = col < 0 || col % 5 == 4;
            image[x, y] = separator || y is 2 or 6 ? Ink :
                col - col / 5 < fill ? accent : dark;
        }

        return image;
    }
}
