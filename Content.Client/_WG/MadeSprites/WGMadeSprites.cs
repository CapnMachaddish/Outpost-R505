using System.Linq;
using Content.Client.Clickable;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Graphics;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.MadeSprites;

/// <summary>A state of a sprite that is made from a picture in memory.</summary>
/// <param name="Corners">Where in the picture each frame is, by facing.</param>
/// <param name="Delays">How long each frame shows, in seconds; null for a state with one.</param>
public readonly record struct WGMadeState(string Name, Vector2i[][] Corners, IReadOnlyList<float>? Delays = null);

/// <summary>
/// Makes sprites from pictures that are in no file: what players draw, and what is drawn out from that. Only the engine
/// can make a sprite's states, and only from files, so each state starts as a blank one that ships with the game
/// (<c>Tools/_WG/MadeSprites/blanks.py</c>) and gets its pictures here.
/// </summary>
public sealed partial class WGMadeSprites
{
    [Dependency] private IClickMapManager _clicks = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private ILogManager _logs = default!;

    /// <summary>The most frames there are blank states for. An animation with more is shown with fewer.</summary>
    public const int MaxFrames = 32;


    private const int Facings = 4;

    /// <summary>The most unused states of a name that are kept.</summary>
    private const int MaxSpare = 32;

    private static readonly ResPath Blanks = new("/Textures/_WG/MadeSprites");

    private readonly Dictionary<(string Name, int Frames), Stack<RSI.State>> _spare = new();
    private readonly HashSet<(string, int)> _missing = new();

    /// <summary>Makes a sprite. It isn't in the resource cache, so it goes once nothing draws it.</summary>
    /// <param name="path">A name to tell it by. There is no file there.</param>
    /// <param name="size">The size of a frame.</param>
    /// <param name="sheet">The picture with all the frames. It can be disposed of afterwards.</param>
    /// <param name="srgb">False for data, such as displacement maps, that must reach the shader as stored.</param>
    public RSI Make(ResPath path, Vector2i size, Image<Rgba32> sheet, IEnumerable<WGMadeState> states, bool srgb = true)
    {
        var load = TextureLoadParameters.Default;
        load.Srgb = srgb;
        var texture = _clyde.LoadTextureFromImage(sheet, path.ToString(), load);
        var rsi = new RSI(size, path);
        var offsets = new Dictionary<RSI.StateId, Vector2i[][]>();
        foreach (var made in states)
        {
            var shown = Thin(made);
            var count = shown.Corners[0].Length;
            if (Take(shown.Name, count) is not { } state)
                continue;

            for (var f = 0; f < Facings; f++)
            {
                for (var i = 0; i < count; i++)
                {
                    state.Icons[f][i] = new AtlasTexture(texture, UIBox2.FromDimensions(shown.Corners[f][i], size));
                }
            }

            var total = 0f;
            for (var i = 0; i < count; i++)
            {
                total += state.Delays[i] = shown.Delays?[i] ?? 1f;
            }

            state.TotalDelay = total;
            rsi.AddState(state);
            offsets[state.StateId] = shown.Corners;
        }

        (_clicks as ClickMapManager)?.Note(rsi, sheet, offsets);
        return rsi;
    }

    /// <summary>Lets go of the click map of a sprite that is no longer drawn. It would be kept otherwise, and the sprite with it.</summary>
    public void Forget(RSI rsi)
    {
        (_clicks as ClickMapManager)?.Forget(rsi);
    }

    /// <summary>Where the frames of a state are in a sheet that has only them, facing by facing, as an RSI's file has.</summary>
    public static Vector2i[][] InRows(Vector2i sheet, Vector2i size, int frames)
    {
        var across = sheet.X / size.X;
        if (across == 0 || across * (sheet.Y / size.Y) < Facings * frames)
            throw new ArgumentException($"A sheet of {sheet} is too small for {frames} frames of {size} in {Facings} facings.");

        var corners = new Vector2i[Facings][];
        for (var f = 0; f < Facings; f++)
        {
            corners[f] = new Vector2i[frames];
            for (var i = 0; i < frames; i++)
            {
                var at = f * frames + i;
                corners[f][i] = new Vector2i(at % across * size.X, at / across * size.Y);
            }
        }

        return corners;
    }

    /// <summary>
    /// A blank sprite that is loaded under its real size, for something that can only be drawn by its path in the resource
    /// cache.
    /// </summary>
    public RSIResource Blank(string name)
    {
        var resource = new RSIResource();
        resource.Load(IoCManager.Instance!, Blanks / $"{name}.rsi");
        return resource;
    }

    /// <summary>The same state with no more frames than there are blank states for, each shown longer.</summary>
    private static WGMadeState Thin(WGMadeState state)
    {
        var count = state.Corners[0].Length;
        if (count <= MaxFrames)
            return state;

        var delays = new float[MaxFrames];
        for (var i = 0; i < count; i++)
        {
            delays[i * MaxFrames / count] += state.Delays?[i] ?? 1f;
        }

        var kept = Enumerable.Range(0, MaxFrames).Select(i => (i * count + MaxFrames - 1) / MaxFrames).ToArray();
        return new WGMadeState(state.Name, state.Corners.Select(frames => kept.Select(i => frames[i]).ToArray()).ToArray(), delays);
    }

    /// <summary>A blank state that nothing else uses, or null if none ships by that name.</summary>
    private RSI.State? Take(string name, int frames)
    {
        var key = (name, frames);
        if (_spare.TryGetValue(key, out var spare) && spare.TryPop(out var state))
            return state;

        if (_missing.Contains(key))
            return null;

        try
        {
            var blank = Blank(SetOf(name, frames)).RSI;
            // They are given other pictures, with click maps of their own.
            Forget(blank);
            foreach (var one in blank)
            {
                var known = _spare.GetOrNew((one.StateId.Name!, one.DelayCount));
                if (known.Count < MaxSpare)
                    known.Push(one);
            }
        }
        catch (Exception e)
        {
            _logs.GetSawmill("wg.made_sprites").Error($"The blank sprite for {name} with {frames} frames didn't load: {e}");
        }

        if (_spare.TryGetValue(key, out spare) && spare.TryPop(out state))
            return state;

        _missing.Add(key);
        _logs.GetSawmill("wg.made_sprites").Error($"There is no blank state {name} with {frames} frames, so it isn't drawn.");
        return null;
    }

    /// <summary>The file a blank state is in, together with those that are mostly wanted with it.</summary>
    private static string SetOf(string name, int frames)
    {
        if (frames == 1)
        {
            if (name is "behind" or "body" or "front")
                return "body";

            if (name is "jumpsuit" or "outerClothing" or "gloves" or "shoes" or "fire" || name.EndsWith("-short"))
                return "maps";

            // A run of a custom body's parts, such as Behind-1-0: its depth, its place there and the step of its loop.
            if (name.Split('-') is [_, var run, _])
                return $"slice-{run}";
        }

        return $"one-{frames}";
    }
}