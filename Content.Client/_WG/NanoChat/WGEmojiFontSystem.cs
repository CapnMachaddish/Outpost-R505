using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.NanoChat;

/// <summary>
/// Gives every font picked by a markup font tag the stylesheet's Chinese and symbol fonts and the emoji font as
/// fallbacks (#982), so ColoTalk messages, and any copied into game chat, show their emoji instead of boxes. Game chat
/// other than LOOC and OOC strips emoji on the server.
/// </summary>
public sealed partial class WGEmojiFontSystem : EntitySystem
{
    [Dependency] private FontTagHijackHolder _hijack = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IResourceCache _cache = default!;

    /// <summary>The monochrome emoji font that ships with the game.</summary>
    public const string EmojiFont = "/Fonts/NotoEmoji.ttf";

    /// <summary>What the stylesheet's text falls back on, with the emoji font last.</summary>
    private static readonly string[] Fallbacks =
    {
        "/Fonts/NotoSans/NotoSansSC-Regular.ttf",
        "/Fonts/NotoSans/NotoSansSymbols-Regular.ttf",
        "/Fonts/NotoSans/NotoSansSymbols2-Regular.ttf",
        EmojiFont,
    };

    private readonly Dictionary<(string, int), Font> _fonts = new();
    private FontTagHijack? _previous;

    public override void Initialize()
    {
        base.Initialize();
        _previous = _hijack.Hijack;
        _hijack.Hijack = Resolve;
        _hijack.HijackUpdated();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _hijack.Hijack = _previous;
        _fonts.Clear();
    }

    private Font? Resolve(ProtoId<FontPrototype> id, int size)
    {
        if (_fonts.TryGetValue((id.Id, size), out var cached))
            return cached;

        var primary = _previous?.Invoke(id, size);
        if (primary == null)
        {
            if (!_prototype.TryIndex(id, out var font))
                return null;

#pragma warning disable CS0618 // A font tag names a font prototype, and its path is the only way to that font.
            primary = new VectorFont(_cache.GetResource<FontResource>(font.Path), size);
#pragma warning restore CS0618
        }

        var stacked = new StackedFont(primary, _cache.GetFont(Fallbacks, size));
        _fonts[(id.Id, size)] = stacked;
        return stacked;
    }

    /// <summary>The default UI text font with the emoji font behind it, for controls that show emoji.</summary>
    public static Font Stack(int size)
    {
        return Stack(IoCManager.Resolve<IResourceCache>(), size);
    }

    /// <summary>
    /// The stylesheet's base text stack (Latin, Chinese and symbols) with the emoji font last, so a control keeps its
    /// usual look and only emoji fall through.
    /// </summary>
    public static Font Stack(IResourceCache cache, int size)
    {
        return new StackedFont(cache.GetFont("/Fonts/NotoSans/NotoSans-Regular.ttf", size), cache.GetFont(Fallbacks, size));
    }
}
