using Content.Shared._WG.BodyRig;
using Robust.Client.Graphics;

namespace Content.Client._WG.BodyRig;

// Pictures that are drawn out for a body when they are first shown: garments, cloaks, maps and wounds. Bodies are made by
// players, so whatever goes wrong with one is logged and goes no further: nobody else's is drawn any worse for it, and
// nothing is thrown at the systems that show it.
public sealed partial class BodyRigSystem
{
    /// <summary>What was logged of bodies already.</summary>
    private readonly HashSet<(string Body, string What)> _failed = new();

    private int _madeCount;

    /// <summary>A picture drawn out for a body.</summary>
    /// <param name="Frames">Each a sheet of the body's canvas.</param>
    /// <param name="Delays">How long each shows, in seconds.</param>
    /// <param name="Srgb">False for a map.</param>
    private sealed record Drawing(string State, List<byte[]> Frames, float[] Delays, bool Srgb = true)
    {
        public BodyRigArt Pack(int canvas)
        {
            return new BodyRigArt(canvas, new[] { new BodyRigState(State, Frames, Frames.Count > 1 ? Delays : null) }, Srgb);
        }
    }

    /// <summary>Logs what went wrong with a body, once.</summary>
    private void Fail(string body, string what, Exception e)
    {
        if (_failed.Add((body, what)))
            Log.Error($"{what} of custom body {body} threw: {e}");
    }

    /// <summary>
    /// A picture of a body, drawn the first time it is asked for and counted towards what the body or its frame takes. Null
    /// for one that can't be, which isn't tried again.
    /// </summary>
    /// <param name="most">How many are kept. Over them all are made again.</param>
    /// <param name="posed">The frame it is kept with, or null for the standing body.</param>
    /// <param name="what">What it is, which starts its name.</param>
    private RSI? Make<TKey>(
        Dictionary<TKey, (RSI? Art, long Bytes)> known,
        TKey key,
        int most,
        BodyRigVariant variant,
        BodyRigPosed? posed,
        string what,
        Func<Drawing?> draw) where TKey : notnull
    {
        if (known.TryGetValue(key, out var kept))
            return kept.Art;

        if (known.Count >= most)
            CountCloth(variant, posed, -Drop(known));

        (RSI?, long) made = default;
        try
        {
            if (draw() is { } drawing)
            {
                var art = drawing.Pack(variant.Canvas);
                made = (LoadRsi($"{what}{++_madeCount}", $"A {what} of custom body {variant.Key}", art), art.Bytes);
            }
        }
        catch (Exception e)
        {
            Fail(variant.Key, $"Drawing a {what}", e);
        }

        known[key] = made;
        CountCloth(variant, posed, made.Item2);
        return made.Item1;
    }

    /// <summary>Lets go of pictures of a body. Returns how large they were.</summary>
    private long Drop<TKey>(Dictionary<TKey, (RSI? Art, long Bytes)> known) where TKey : notnull
    {
        var bytes = 0L;
        foreach (var (art, size) in known.Values)
        {
            Forget(art);
            bytes += size;
        }

        known.Clear();
        return bytes;
    }

    /// <summary>Counts pictures towards what the body or its frame takes, unless that was let go of already.</summary>
    private void CountCloth(BodyRigVariant variant, BodyRigPosed? posed, long bytes)
    {
        if (posed != null)
        {
            if (!_baked.Contains(posed))
                return;

            posed.Bytes += bytes;
            _poseBytes += bytes;
            posed.Variant.PoseBytes += bytes;
        }
        else if (!variant.Evicted)
        {
            variant.Bytes += bytes;
            _variantBytes += bytes;
        }
    }
}
