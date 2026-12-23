using System.IO;
using Content.Client._WG.Headshot;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._WG.ChatPortraits;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Graphics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Content.Client._WG.ChatPortraits;

/// <summary>Keeps the small headshots chat lines draw, and takes them off the lines when they are removed or turned off.</summary>
public sealed partial class WGChatPortraitSystem : EntitySystem
{
    /// <summary>The longest side of the copy chat draws. The full image shrunk this far as it is drawn looks ragged.</summary>
    private const int ThumbnailSize = 64;

    private static readonly TextureLoadParameters Parameters =
        TextureLoadParameters.Default with { SampleParameters = new TextureSampleParameters { Filter = true } };

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private HeadshotSystem _headshots = default!;

    private readonly Dictionary<string, Texture> _thumbnails = new();

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, WGChatPortraitCVars.Enabled, OnEnabledChanged);
        _headshots.ImageReceived += OnImage;
        _headshots.Forgotten += OnForgotten;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _headshots.ImageReceived -= OnImage;
        _headshots.Forgotten -= OnForgotten;
        ClearThumbnails();
        // The chat history outlives the connection these pictures came over.
        _ui.GetUIController<ChatUIController>().WgDropPortraits(null, redraw: false);
    }

    /// <summary>The picture to draw for a hash, or null while it isn't here.</summary>
    public Texture? Get(string hash)
    {
        return _thumbnails.GetValueOrDefault(hash);
    }

    /// <summary>The full picture for a hash, for the one that opens on hover, or null while it isn't here.</summary>
    public Texture? GetFull(string hash)
    {
        return _headshots.GetTexture(hash);
    }

    /// <summary>Gets the picture for a line that has just come in: from the image if it is already here, else from the server.</summary>
    public void Prepare(string hash)
    {
        _headshots.Request(hash);
        MakeThumbnail(hash);
    }

    private void OnEnabledChanged(bool enabled)
    {
        if (enabled)
            return;

        _ui.GetUIController<ChatUIController>().WgDropPortraits(null);
        ClearThumbnails();
    }

    private void OnImage(string hash)
    {
        if (_cfg.GetCVar(WGChatPortraitCVars.Enabled))
            MakeThumbnail(hash);
    }

    private void MakeThumbnail(string hash)
    {
        if (!_thumbnails.ContainsKey(hash) && _headshots.GetImage(hash) is { } png && Shrink(png) is { } thumbnail)
            _thumbnails[hash] = thumbnail;
    }

    private void OnForgotten(string? hash)
    {
        _ui.GetUIController<ChatUIController>().WgDropPortraits(hash);
        if (hash == null)
            ClearThumbnails();
        else if (_thumbnails.Remove(hash, out var thumbnail))
            (thumbnail as IDisposable)?.Dispose();
    }

    private Texture? Shrink(byte[] png)
    {
        try
        {
            using var image = Image.Load<Rgba32>(new MemoryStream(png, false));
            var scale = MathF.Min(1f, ThumbnailSize / (float) Math.Max(image.Width, image.Height));
            var width = Math.Max(1, (int) MathF.Round(image.Width * scale));
            var height = Math.Max(1, (int) MathF.Round(image.Height * scale));
            using var small = image.Clone(context => context.Resize(width, height));
            return Texture.LoadFromImage(small, "chat-portrait", Parameters);
        }
        catch (Exception e)
        {
            Log.Warning($"Unreadable headshot image: {e.Message}");
            return null;
        }
    }

    private void ClearThumbnails()
    {
        foreach (var thumbnail in _thumbnails.Values)
        {
            (thumbnail as IDisposable)?.Dispose();
        }

        _thumbnails.Clear();
    }
}
