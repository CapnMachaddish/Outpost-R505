using System.Linq;
using Content.Client.Clickable;
using Content.Shared._WG.CustomMarkings;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Utility;

namespace Content.Client._WG.CustomMarkings;

// Sprites made from art: cut to a body, moved along with its frames and loops, or its glowing pixels alone. A body that
// moves needs many, so they are loaded outside the resource cache, which never drops what it loaded, and the ones not
// shown for the longest go when there are too many.
public sealed partial class CustomMarkingSystem
{
    /// <summary>The most of them kept, besides what bodies wear.</summary>
    public const int MaxMade = 512;

    private readonly Dictionary<string, Made> _made = new();
    private readonly Dictionary<RSI, Made> _madeBySprite = new();

    /// <summary>The sprites each body shows when nothing moves it, which its layers go back to.</summary>
    private readonly Dictionary<EntityUid, HashSet<RSI>> _standing = new();

    /// <summary>How many there can be before the next eviction.</summary>
    private int _evictOver = MaxMade;

    /// <summary>Counts evictions, so what holds on to made sprites knows to look them up again.</summary>
    private int _evictions;

    private long _madeClock;

    /// <summary>A sprite made from art, and the hash or draft it was made from.</summary>
    private sealed class Made(string name, string hash, RSI rsi)
    {
        public readonly string Name = name;
        public readonly string Hash = hash;
        public readonly RSI Rsi = rsi;
        public long LastShown;
    }

    /// <summary>The sprite of art made from fetched art or a draft. Null when it doesn't load.</summary>
    private RSI? Derived(string hash, CustomMarkingArt art)
    {
        // Named after itself, so the same art is one RSI however it was reached.
        var name = $"{hash}-{art.Fingerprint()}";
        if (!_made.TryGetValue(name, out var made))
        {
            _resources.Store(name, art.ToPng(), art.GetFrameTimes(), pingPong: art.PingPongs);
            if (LoadOutsideCache(name) is not { } rsi)
            {
                _resources.Remove(name);
                return null;
            }

            made = new Made(name, hash, rsi);
            _made[name] = made;
            _madeBySprite[rsi] = made;
        }

        made.LastShown = ++_madeClock;
        return made.Rsi;
    }

    /// <summary>Loads what is stored under a name as an RSI that goes when nothing refers to it any more.</summary>
    private RSI? LoadOutsideCache(string name)
    {
        try
        {
            var resource = new RSIResource();
            resource.Load(IoCManager.Instance!, CustomMarkingResources.PathFor(name));
            return resource.RSI;
        }
        catch (Exception e)
        {
            Log.Error($"Custom marking art {name} didn't load: {e.Message}");
            return null;
        }
    }

    /// <summary>Notes that a sprite is shown now.</summary>
    private void NoteShown(RSI rsi)
    {
        if (_madeBySprite.TryGetValue(rsi, out var made))
            made.LastShown = ++_madeClock;
    }

    /// <summary>Notes a sprite a body's layer shows when nothing moves it.</summary>
    private void NoteStanding(EntityUid uid, RSI rsi)
    {
        NoteShown(rsi);
        // Whole art isn't made, but what is shown of it in a frame is, so the body is noted all the same.
        var standing = _standing.GetOrNew(uid);
        if (_madeBySprite.ContainsKey(rsi))
            standing.Add(rsi);
    }

    /// <summary>Evicts made sprites when there are too many. Between frames, so nothing is being put together from them.</summary>
    private void CheckMade()
    {
        if (_made.Count <= _evictOver)
            return;

        EvictMade(MaxMade - MaxMade / 4);
        // When bodies wear more than that, the rest is not gone through again for every new one.
        _evictOver = Math.Max(MaxMade, _made.Count + MaxMade / 4);
    }

    /// <summary>Drops the made sprites not shown for the longest until this many are left, but none a body shows.</summary>
    private void EvictMade(int keep)
    {
        var shown = new HashSet<RSI>();
        foreach (var (uid, standing) in _standing.ToArray())
        {
            if (!TryComp<SpriteComponent>(uid, out var sprite))
            {
                _standing.Remove(uid);
                continue;
            }

            shown.UnionWith(standing);
            foreach (var layer in sprite.AllLayers)
            {
                if (layer.ActualRsi is { } rsi)
                    shown.Add(rsi);
            }
        }

        var old = _made.Values.Where(made => !shown.Contains(made.Rsi)).OrderBy(made => made.LastShown);
        Forget(old.Take(Math.Max(0, _made.Count - keep)).ToList());
    }

    /// <summary>Drops everything made from a hash or a draft.</summary>
    private void ForgetMade(string hash)
    {
        Forget(_made.Values.Where(made => made.Hash == hash).ToList());
        foreach (var key in _cut.Keys.Where(key => key.StartsWith($"{hash}|")).ToList())
        {
            _cut.Remove(key);
        }
    }

    private void Forget(List<Made> gone)
    {
        if (gone.Count == 0)
            return;

        var sprites = new HashSet<RSI>();
        foreach (var made in gone)
        {
            _made.Remove(made.Name);
            _madeBySprite.Remove(made.Rsi);
            _resources.Remove(made.Name);
            sprites.Add(made.Rsi);
            ForgetClicks(made.Rsi);
        }

        foreach (var (key, cut) in _cut.ToArray())
        {
            if (cut != null && (Goes(cut.Rsi) || Goes(cut.Glow)))
                _cut.Remove(key);
        }

        foreach (var standing in _standing.Values)
        {
            standing.ExceptWith(sprites);
        }

        _evictions++;

        bool Goes(RSI? rsi) => rsi != null && sprites.Contains(rsi);
    }

    /// <summary>The click map keeps every RSI it knows, so one that is to go has to be forgotten there too.</summary>
    private void ForgetClicks(RSI rsi)
    {
        (_clickMap as ClickMapManager)?.Forget(rsi);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        Forget(_made.Values.ToList());
        foreach (var key in _drafts.ToList())
        {
            ForgetDraft(key);
        }

        _standing.Clear();
    }
}
