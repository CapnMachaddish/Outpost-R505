using Content.Shared._WG.CustomMarkings;

namespace Content.Client._WG.CustomMarkings;

// Markings being drawn and not saved, for the character studio's dolls to wear. Each lives under a key only this
// client knows, loaded outside the resource cache, which can't drop what it loaded, so forgetting one frees it.
public sealed partial class CustomMarkingSystem
{
    private const string DraftPrefix = "draft-";

    private readonly HashSet<string> _drafts = new();

    private int _draftCount;

    /// <summary>Keeps art under a new key, to be worn like a hash. Null when it can't be drawn.</summary>
    public string? RegisterDraft(CustomMarkingArt art)
    {
        var key = $"{DraftPrefix}{++_draftCount}";
        Store(key, art.ToPng(), art.GetFrameTimes(), art.Erase, art.PingPongs, art.HasGlow() ? art.Glow : null);
        if (LoadOutsideCache(key) is not { } rsi)
        {
            _resources.Remove(key);
            return null;
        }

        _drafts.Add(key);
        _art[key] = rsi;
        return key;
    }

    /// <summary>Forgets a draft and everything made from it.</summary>
    public void ForgetDraft(string key)
    {
        if (!_drafts.Remove(key))
            return;

        if (_art.Remove(key, out var rsi))
            ForgetClicks(rsi);
        _decoded.Remove(key);
        _eraseMasks.Remove(key);
        _resources.Remove(key);
        ForgetMade(key);
    }
}
