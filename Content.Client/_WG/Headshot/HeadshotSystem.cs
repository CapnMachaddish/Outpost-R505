using System.IO;
using Content.Client.Examine;
using Content.Shared._WG.Headshot;
using Content.Shared.GameTicking;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._WG.Headshot;

/// <summary>Adds the examined character's headshot to the examine tooltip, downloading each image once.</summary>
public sealed partial class HeadshotSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>The server's show event comes just before its examine response, so an older one is stale.</summary>
    private static readonly TimeSpan PendingTimeout = TimeSpan.FromSeconds(5);

    private readonly Dictionary<string, Texture> _textures = new();

    /// <summary>The PNG each texture was loaded from, for a smaller copy of it.</summary>
    private readonly Dictionary<string, byte[]> _images = new();

    /// <summary>Portraits this system created, filled in when their image arrives and cleared on reset.</summary>
    private readonly List<(string Hash, HeadshotPortrait Rect)> _portraits = new();

    /// <summary>When each image still on its way was asked for; asked again once that is stale.</summary>
    private readonly Dictionary<string, TimeSpan> _requested = new();

    private (EntityUid Target, string Hash, TimeSpan Time)? _pending;

    /// <summary>Raised when the server answers a preview request from the profile editor.</summary>
    public event Action<HeadshotPreviewResultEvent>? PreviewReceived;

    /// <summary>Raised with its hash when an image has arrived and loaded.</summary>
    public event Action<string>? ImageReceived;

    /// <summary>Raised when a headshot is gone, by its hash: staff removed it, or null when a round restart took them all.</summary>
    public event Action<string?>? Forgotten;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<HeadshotShowEvent>(OnShow);
        SubscribeNetworkEvent<HeadshotImageEvent>(OnImage);
        SubscribeNetworkEvent<HeadshotPreviewResultEvent>(ev => PreviewReceived?.Invoke(ev));
        SubscribeNetworkEvent<HeadshotRemovedEvent>(OnRemoved);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ =>
        {
            Reset();
            Forgotten?.Invoke(null);
        });
        SubscribeLocalEvent<ExamineServerInfoShownEvent>(OnServerInfoShown);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        Reset();
    }

    public void RequestPreview(string url)
    {
        RaiseNetworkEvent(new HeadshotPreviewRequestEvent(url));
    }

    /// <summary>Decodes PNG bytes from the server, or returns null if they are unreadable.</summary>
    public Texture? LoadTexture(byte[] png)
    {
        try
        {
            // Filtered, so the image scales smoothly between thumbnail and full size.
            var parameters = TextureLoadParameters.Default with { SampleParameters = new TextureSampleParameters { Filter = true } };
            return Texture.LoadFromPNGStream(new MemoryStream(png), "headshot", parameters);
        }
        catch (Exception e)
        {
            Log.Warning($"Unreadable headshot image: {e.Message}");
            return null;
        }
    }

    private void OnShow(HeadshotShowEvent ev)
    {
        _pending = (GetEntity(ev.Target), ev.Hash, _timing.RealTime);
        Request(ev.Hash);
    }

    private void OnImage(HeadshotImageEvent ev)
    {
        _requested.Remove(ev.Hash);
        if (_textures.ContainsKey(ev.Hash) || LoadTexture(ev.Png) is not { } texture)
            return;

        _textures[ev.Hash] = texture;
        _images[ev.Hash] = ev.Png;
        _portraits.RemoveAll(p => p.Rect.Disposed);
        foreach (var (hash, rect) in _portraits)
        {
            if (hash == ev.Hash)
                rect.Texture = texture;
        }

        ImageReceived?.Invoke(ev.Hash);
    }

    private void OnRemoved(HeadshotRemovedEvent ev)
    {
        foreach (var (hash, rect) in _portraits)
        {
            if (hash == ev.Hash)
                rect.Texture = null;
        }

        _portraits.RemoveAll(p => p.Hash == ev.Hash);
        _requested.Remove(ev.Hash);
        _images.Remove(ev.Hash);
        if (_pending?.Hash == ev.Hash)
            _pending = null;

        if (_textures.Remove(ev.Hash, out var texture))
            (texture as IDisposable)?.Dispose();

        Forgotten?.Invoke(ev.Hash);
    }

    /// <summary>The full image for a hash, or null while it isn't here.</summary>
    public Texture? GetTexture(string hash)
    {
        return _textures.GetValueOrDefault(hash);
    }

    /// <summary>The PNG for a hash, or null while it isn't here.</summary>
    public byte[]? GetImage(string hash)
    {
        return _images.GetValueOrDefault(hash);
    }

    private void OnServerInfoShown(ExamineServerInfoShownEvent ev)
    {
        if (_pending is not { } pending || pending.Target != ev.Target)
            return;

        _pending = null;
        if (_timing.RealTime - pending.Time > PendingTimeout)
            return;

        var rect = CreatePortrait(pending.Hash);
        rect.Margin = new Thickness(0, 4);
        ev.Box.AddChild(rect);
        rect.SetPositionInParent(1);
    }

    /// <summary>
    /// A portrait for a hash the server has just shown this client, filled in when its image arrives. Asks for the
    /// image unless it is cached or already on its way.
    /// </summary>
    public HeadshotPortrait CreatePortrait(string hash)
    {
        Request(hash);
        var rect = new HeadshotPortrait
        {
            HorizontalAlignment = Control.HAlignment.Center,
            Texture = _textures.GetValueOrDefault(hash),
        };

        _portraits.RemoveAll(p => p.Rect.Disposed);
        _portraits.Add((hash, rect));
        return rect;
    }

    /// <summary>Asks for a headshot the server has just shown this client, unless it is cached or already on its way.</summary>
    public void Request(string hash)
    {
        var now = _timing.RealTime;
        if (_textures.ContainsKey(hash)
            || _requested.TryGetValue(hash, out var sent) && now - sent < PendingTimeout)
            return;

        _requested[hash] = now;
        RaiseNetworkEvent(new HeadshotRequestEvent(hash));
    }

    private void Reset()
    {
        foreach (var (_, rect) in _portraits)
        {
            rect.Texture = null;
        }

        foreach (var texture in _textures.Values)
        {
            (texture as IDisposable)?.Dispose();
        }

        _portraits.Clear();
        _textures.Clear();
        _images.Clear();
        _requested.Clear();
        _pending = null;
    }
}
