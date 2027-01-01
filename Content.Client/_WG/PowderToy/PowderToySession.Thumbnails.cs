using System.Linq;
using Content.Client._WG.PowderToy.Engine;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.PowderToy;

public sealed partial class PowderToySession
{
    private const int Shrink = 4;
    public const int ThumbnailWidth = Width / Shrink;
    public const int ThumbnailHeight = Height / Shrink;

    // Fire and glows build up over several frames.
    private const int GlowPasses = 7;

    private static readonly int Views = Enum.GetValues<PowderView>().Length;
    private static readonly PowderView[] ThumbnailOrder = Enum.GetValues<PowderView>()
        .OrderBy(v => v is PowderView.Fire or PowderView.Blob or PowderView.Fancy ? 0 : 1).ToArray();

    private readonly Rgba32[] _thumbnail = new Rgba32[ThumbnailWidth * ThumbnailHeight];
    private readonly Rgba32[]?[] _thumbnails = new Rgba32[Views][];
    private readonly int[] _thumbnailVersions = new int[Views];
    private PowderRenderer? _thumbnailRenderer;
    private bool _thumbnailTurn;
    private int _thumbnailStep;

    // Steps taken since the simulation last changed.
    private int _thumbnailSteps;

    /// <summary>Whether nothing moves, so no pictures are drawn, but some small ones are still out of date.</summary>
    private bool NeedsThumbnails
    {
        get
        {
            lock (_lock)
            {
                return (Paused || _idle) && _thumbnailSteps < 2 * (GlowPasses + Views);
            }
        }
    }

    /// <summary>Whether to keep a small picture of every view up to date.</summary>
    public bool Thumbnails;

    /// <summary>Copies a view's small picture if it is newer than the one already seen. Returns its version.</summary>
    public int TakeThumbnail(PowderView view, int seen, Rgba32[] into)
    {
        lock (_lock)
        {
            var version = _thumbnailVersions[(int) view];
            if (version != seen && _thumbnails[(int) view] is { } pixels)
                Array.Copy(pixels, into, pixels.Length);

            return version;
        }
    }

    /// <summary>
    /// Does one step, so that fourteen views don't hold up the picture: first fire and glows build up, once for all the
    /// views that have them, and then each view is drawn.
    /// </summary>
    private void DrawThumbnail(PowderSimulation sim)
    {
        var step = _thumbnailStep;
        _thumbnailStep = (step + 1) % (GlowPasses + Views);
        lock (_lock)
        {
            _thumbnailSteps++;
        }

        _thumbnailRenderer ??= new PowderRenderer { KeepFire = true };
        if (step < GlowPasses)
        {
            _thumbnailRenderer.Glow(sim, step == 0);
            return;
        }

        // The views with fire first, before the others clear away what built up.
        var view = ThumbnailOrder[step - GlowPasses];
        _thumbnailRenderer.View = view;
        _thumbnailRenderer.Render(sim);
        ShrinkTo(_thumbnailRenderer.Pixels, _thumbnail);
        lock (_lock)
        {
            var pixels = _thumbnails[(int) view] ??= new Rgba32[_thumbnail.Length];
            Array.Copy(_thumbnail, pixels, pixels.Length);
            _thumbnailVersions[(int) view]++;
        }
    }

    private static void ShrinkTo(Rgba32[] from, Rgba32[] to)
    {
        for (var y = 0; y < ThumbnailHeight; y++)
        {
            for (var x = 0; x < ThumbnailWidth; x++)
            {
                // Halfway between the average and the brightest, so that lone particles don't fade away.
                int red = 0, green = 0, blue = 0, topRed = 0, topGreen = 0, topBlue = 0;
                for (var i = 0; i < Shrink * Shrink; i++)
                {
                    var pixel = from[(y * Shrink + i / Shrink) * Width + x * Shrink + i % Shrink];
                    red += pixel.R;
                    green += pixel.G;
                    blue += pixel.B;
                    topRed = Math.Max(topRed, pixel.R);
                    topGreen = Math.Max(topGreen, pixel.G);
                    topBlue = Math.Max(topBlue, pixel.B);
                }

                const int count = Shrink * Shrink;
                to[y * ThumbnailWidth + x] = new Rgba32((byte) ((red / count + topRed) / 2),
                    (byte) ((green / count + topGreen) / 2), (byte) ((blue / count + topBlue) / 2), 255);
            }
        }
    }
}