using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Content.Client._WG.MadeSprites;
using Content.Shared._WG.CustomMarkings;
using Robust.Client.Graphics;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.CustomMarkings;

/// <summary>
/// Fetched custom marking art by hash, and the sprites made of it, which a sprite layer can draw, facings, frames and all,
/// like any shipped marking. What a sprite can't hold, the art's erase and glow masks, is kept beside it.
/// </summary>
/// <remarks>
/// There is one per resource manager, that is per client. It outlives the entity systems, which are rebuilt on
/// reconnect, so art that was fetched before isn't asked for again.
/// </remarks>
public sealed class CustomMarkingResources
{
    /// <summary>What the paths of the sprites start with. There are no files under them.</summary>
    public static readonly ResPath Prefix = ResPath.Root / "WGCustomMarkings";

    /// <summary>The one state of every RSI here.</summary>
    public const string State = "art";

    private const string TimesFile = "times.bin";
    private const string EraseFile = "erase.bin";
    private const string GlowFile = "glow.bin";

    /// <summary>The sheet as drawn, kept beside the sprite's own when that is laid out to play back and forth.</summary>
    private const string DrawnFile = "drawn.png";

    private static readonly List<CustomMarkingResources> Known = new();

    private readonly WeakReference<IResourceManager> _owner;

    private readonly Dictionary<ResPath, byte[]> _files = new();

    /// <summary>The size of a facing of the art under each name, and how long its frames show as its sprite plays them.</summary>
    private readonly Dictionary<string, (Vector2i Size, int[]? Times)> _shown = new();

    private readonly Dictionary<string, RSI> _loaded = new();

    private CustomMarkingResources(IResourceManager resources)
    {
        _owner = new WeakReference<IResourceManager>(resources);
    }

    /// <summary>The art of the client with this resource manager.</summary>
    public static CustomMarkingResources For(IResourceManager resources)
    {
        lock (Known)
        {
            for (var i = Known.Count - 1; i >= 0; i--)
            {
                var existing = Known[i];
                if (!existing._owner.TryGetTarget(out var owner))
                {
                    Known.RemoveAt(i);
                    continue;
                }

                if (ReferenceEquals(owner, resources))
                    return existing;
            }

            var created = new CustomMarkingResources(resources);
            Known.Add(created);
            return created;
        }
    }

    /// <summary>Full path of the sprite stored under a name: an art hash, or a name made up for art derived from it.</summary>
    public static ResPath PathFor(string name)
    {
        return Prefix / Relative(name);
    }

    private static ResPath Relative(string name)
    {
        return new ResPath($"{name}.rsi");
    }

    /// <summary>
    /// Puts art under a name: a PNG sheet of its frames, as <see cref="CustomMarkingArt.ToPng"/> lays them out, how
    /// long each frame shows, its erase mask and what glows.
    /// </summary>
    /// <param name="size">The size of one facing, for a sheet that isn't art's; art's is read off its sheet.</param>
    /// <param name="pingPong">
    /// Whether the animation plays back to the first frame. A sprite can only run through its frames and start over,
    /// so the sprite gets a sheet with the way back drawn out.
    /// </param>
    public void Store(
        string name,
        byte[] png,
        int[]? frameTimes = null,
        byte[]? erase = null,
        Vector2i? size = null,
        bool pingPong = false,
        byte[]? glow = null)
    {
        var rsi = Relative(name);
        var shownTimes = frameTimes;
        if (pingPong && frameTimes is { Length: > 2 } && Played(png, frameTimes) is { } played)
        {
            _files[rsi / DrawnFile] = png;
            _files[rsi / $"{State}.png"] = played.ToPng();
            shownTimes = played.GetFrameTimes();
        }
        else
        {
            pingPong = false;
            _files.Remove(rsi / DrawnFile);
            _files[rsi / $"{State}.png"] = png;
        }

        if (frameTimes != null && CustomMarkingRules.PackFrameTimes(frameTimes, pingPong) is { } times)
            _files[rsi / TimesFile] = times;
        else
            _files.Remove(rsi / TimesFile);

        if (erase != null && IsMaskLength(erase.Length) && CustomMarkingErase.Any(erase))
            _files[rsi / EraseFile] = erase.AsSpan().ToArray();
        else
            _files.Remove(rsi / EraseFile);

        if (glow != null && CustomMarkingErase.Any(glow))
            _files[rsi / GlowFile] = glow.AsSpan().ToArray();
        else
            _files.Remove(rsi / GlowFile);

        var canvas = CustomMarkingPng.CanvasOf(png);
        _shown[name] = (size ?? new Vector2i(canvas, canvas), shownTimes);
        _loaded.Remove(name);
    }

    /// <summary>A body sprite sheet with its frames in play order, or null when it can't be read.</summary>
    private static CustomMarkingArt? Played(byte[] png, int[] frameTimes)
    {
        if (CustomMarkingPng.Read(png, CustomMarkingPng.CanvasOf(png)) is not { } art || art.Frames != frameTimes.Length)
            return null;

        for (var i = 0; i < frameTimes.Length; i++)
        {
            art.SetFrameTime(i, frameTimes[i]);
        }

        art.PingPong = true;
        return art.Played();
    }

    /// <summary>Makes a sprite of what is stored under a name. Throws if the art isn't right.</summary>
    public RSI Make(string name, WGMadeSprites maker)
    {
        if (!_shown.TryGetValue(name, out var shown) || !TryRead(Relative(name) / $"{State}.png", out var png))
            throw new FileNotFoundException($"There is no custom marking art {name}.");

        using var sheet = Image.Load<Rgba32>(new MemoryStream(png, false));
        var corners = WGMadeSprites.InRows(new Vector2i(sheet.Width, sheet.Height), shown.Size, Math.Max(1, shown.Times?.Length ?? 1));
        var delays = shown.Times?.Select(time => time / 1000f).ToArray();
        return maker.Make(PathFor(name), shown.Size, sheet, new[] { new WGMadeState(State, corners, delays) });
    }

    /// <summary>The same, made once and kept until the art is forgotten.</summary>
    public RSI Load(string name, WGMadeSprites maker)
    {
        if (!_loaded.TryGetValue(name, out var rsi))
            _loaded[name] = rsi = Make(name, maker);

        return rsi;
    }

    /// <summary>Forgets what is under a name. Whatever shows its sprite goes on doing so.</summary>
    public void Remove(string name)
    {
        var rsi = Relative(name);
        _shown.Remove(name);
        _loaded.Remove(name);
        _files.Remove(rsi / $"{State}.png");
        _files.Remove(rsi / TimesFile);
        _files.Remove(rsi / EraseFile);
        _files.Remove(rsi / GlowFile);
        _files.Remove(rsi / DrawnFile);
    }

    public bool Has(string name)
    {
        return _shown.ContainsKey(name);
    }

    /// <summary>The stored PNG sheet as drawn, for the editor to open or export.</summary>
    public bool TryGetPng(string name, [NotNullWhen(true)] out byte[]? png)
    {
        return TryRead(Relative(name) / DrawnFile, out png) || TryRead(Relative(name) / $"{State}.png", out png);
    }

    /// <summary>How long each frame of stored art shows, in milliseconds. Null for a still marking.</summary>
    public int[]? GetFrameTimes(string name)
    {
        return TryRead(Relative(name) / TimesFile, out var packed) ? CustomMarkingRules.UnpackFrameTimes(packed) : null;
    }

    /// <summary>Whether stored art plays back to its first frame.</summary>
    public bool GetPingPong(string name)
    {
        return TryRead(Relative(name) / TimesFile, out var packed) && CustomMarkingRules.UnpackPingPong(packed);
    }

    /// <summary>The erase mask of stored art. False when it has none.</summary>
    public bool TryGetErase(string name, [NotNullWhen(true)] out byte[]? erase)
    {
        return TryRead(Relative(name) / EraseFile, out erase) && IsMaskLength(erase.Length);
    }

    /// <summary>Whether a mask is the size of one for a canvas art can have.</summary>
    private static bool IsMaskLength(int length)
    {
        return length == CustomMarkingRules.EraseBytes
               || length == CustomMarkingRules.EraseBytesFor(CustomMarkingRules.LargeFrameSize);
    }

    /// <summary>The glow mask of stored art, for every frame as drawn. False when nothing glows.</summary>
    public bool TryGetGlow(string name, [NotNullWhen(true)] out byte[]? glow)
    {
        return TryRead(Relative(name) / GlowFile, out glow);
    }

    private bool TryRead(ResPath path, [NotNullWhen(true)] out byte[]? bytes)
    {
        return _files.TryGetValue(path, out bytes);
    }
}
