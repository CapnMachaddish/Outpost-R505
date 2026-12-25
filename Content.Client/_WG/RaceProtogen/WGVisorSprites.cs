using System.Linq;
using Content.Client._WG.BodyRig;
using Content.Client.Clickable;
using Content.Shared._WG.RaceProtogen.Visor;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.RaceProtogen;

/// <summary>A visor in one mood as two sprites: what is lit like the body, and what glows. One with nothing in it is null.</summary>
/// <param name="detail">Pixels of the sprite for one of the body.</param>
/// <param name="bytes">The size of its art.</param>
public sealed class WGVisorSprite(RSI? lit, RSI? glow, int detail, long bytes)
{
    public readonly RSI? Lit = lit;
    public readonly RSI? Glow = glow;
    public readonly int Detail = detail;
    public readonly long Bytes = bytes;

    /// <summary>When it was last asked for, by the count of its owner.</summary>
    public long LastShown;
}

/// <summary>
/// Turns visors into sprites and keeps the ones shown last. They are loaded outside the resource cache, which never drops
/// anything, so one that is gone from here goes once no body wears it.
/// </summary>
public sealed class WGVisorSprites(IPrototypeManager prototypes, BodyRigResources resources, IClickMapManager clicks, ISawmill log)
{
    /// <summary>The one state of each sprite.</summary>
    public const string State = "visor";

    /// <summary>
    /// A few moods each for a crowd. One on a head has at most two sheets of 150 KB, so the bytes below are reached first only
    /// when most of them move.
    /// </summary>
    private const int MaxKept = 256;

    /// <summary>The most bytes of art kept. Those shown last stay, however large.</summary>
    private const long MaxBytes = 48 * 1024 * 1024;

    private const string FileName = "wg-visor";

    private readonly Dictionary<Key, WGVisorSprite?> _sprites = new();
    private long _clock;
    private long _bytes;

    /// <summary>Whether one was made since the screen was last drawn.</summary>
    private bool _made;

    /// <summary>What a sprite is of: a visor's line or none, its mood, and the head or the outline it is on.</summary>
    private readonly record struct Key(string Code, string Mood, string Screen, bool Still);

    /// <summary>The screen is drawn again, so another sprite can be made.</summary>
    public void NextFrame()
    {
        _made = false;
    }

    /// <summary>
    /// The sprite of a visor in a mood on the head of a species, null for a line that isn't a visor. False when it has to be
    /// made and another one was since the screen was last drawn.
    /// </summary>
    /// <param name="now">Whether it is made all the same.</param>
    public bool OnHead(string code, WGVisorMoodPrototype mood, WGVisorHeadPrototype head, bool still, bool now, out WGVisorSprite? sprite)
    {
        return Get(new Key(code, mood.ID, head.ID, still), WGVisorScreen.HeadDetail, now, out sprite, () =>
            WGVisorCode.Read(code, prototypes) is { } design && prototypes.TryIndex<WGVisorOutlinePrototype>(design.Outline, out var outline)
                ? WGVisorRaster.Draw(design, mood, WGVisorScreen.OnHead(design, head, outline), prototypes, still)
                : null);
    }

    /// <summary>
    /// As <see cref="OnHead"/>, on a custom body. Without a visor of the player's making it is the art of the part in the
    /// color of the mood, and null when that is as it was drawn.
    /// </summary>
    /// <param name="moves">Whether something plays over it, which needs a sprite even of art as it was drawn.</param>
    public bool OnBody(string code, WGVisorMoodPrototype mood, WGVisorCut cut, bool still, bool moves, bool now, out WGVisorSprite? sprite)
    {
        return code.Length > 0
            ? Get(new Key(code, mood.ID, cut.Screen.Key, still), cut.Detail, now, out sprite, () => WGVisorCode.Read(code, prototypes) is { } design
                ? WGVisorRaster.Draw(design, mood, cut.Screen, prototypes, still)
                : null)
            : Get(new Key(string.Empty, mood.ID, cut.ArtKey, !moves), cut.Detail, now, out sprite, () => WGVisorRaster.DrawArt(cut, mood, moves));
    }

    private bool Get(Key key, int detail, bool now, out WGVisorSprite? sprite, Func<WGVisorPicture?> draw)
    {
        if (!_sprites.TryGetValue(key, out sprite))
        {
            if (_made && !now)
                return false;

            _made = true;
            sprite = draw() is { } picture ? Load(picture, detail) : null;
            if (_sprites.Count >= MaxKept)
                Forget(MaxKept / 4);
            while (_sprites.Count > 0 && _bytes + (sprite?.Bytes ?? 0) > MaxBytes)
            {
                Forget(Math.Max(1, _sprites.Count / 4));
            }

            _sprites[key] = sprite;
            _bytes += sprite?.Bytes ?? 0;
        }

        if (sprite != null)
            sprite.LastShown = ++_clock;
        return true;
    }

    /// <summary>Forgets every sprite, for when the shapes changed.</summary>
    public void Clear()
    {
        Forget(_sprites.Count);
    }

    private WGVisorSprite? Load(WGVisorPicture picture, int detail)
    {
        RSI? lit = null, glow = null;
        var bytes = 0L;
        // A screen that glows as a whole has nothing for the other sprite, and so takes half as much.
        if (HasPixels(picture.Lit))
        {
            if ((lit = Load(picture.Size, picture.Lit, picture.Delays)) == null)
                return null;

            bytes += BytesOf(picture.Lit);
        }

        if (HasPixels(picture.Glow))
        {
            if ((glow = Load(picture.Size, picture.Glow, picture.Delays)) == null)
                return null;

            bytes += BytesOf(picture.Glow);
        }

        return new WGVisorSprite(lit, glow, detail, bytes);
    }

    private static bool HasPixels(List<byte[]> frames)
    {
        foreach (var frame in frames)
        {
            for (var i = 3; i < frame.Length; i += 4)
            {
                if (frame[i] > 0)
                    return true;
            }
        }

        return false;
    }

    private static long BytesOf(List<byte[]> frames)
    {
        var bytes = 0L;
        foreach (var frame in frames)
        {
            bytes += frame.Length;
        }

        return bytes;
    }

    private RSI? Load(int size, List<byte[]> frames, List<float> delays)
    {
        try
        {
            resources.Store(FileName, State, size, frames, delays);
            var resource = new RSIResource();
            resource.Load(IoCManager.Instance!, BodyRigResources.PathFor(FileName));
            return resource.RSI;
        }
        catch (Exception e)
        {
            log.Error($"A visor didn't load: {e.Message}");
            return null;
        }
        finally
        {
            resources.Remove(FileName);
        }
    }

    private void Forget(int count)
    {
        var old = _sprites.OrderBy(entry => entry.Value?.LastShown ?? 0).Take(count).ToList();
        foreach (var (key, sprite) in old)
        {
            _sprites.Remove(key);
            if (sprite == null)
                continue;

            _bytes -= sprite.Bytes;
            // The click map keeps every sprite it was shown.
            foreach (var rsi in new[] { sprite.Lit, sprite.Glow })
            {
                if (rsi != null)
                    (clicks as ClickMapManager)?.Forget(rsi);
            }
        }
    }
}
