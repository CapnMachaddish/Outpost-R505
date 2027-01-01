using Content.Shared._WG.PowderToy;
using Robust.Client;

namespace Content.Client._WG.PowderToy;

/// <summary>Asks the server for the shared gallery and passes on what it answers.</summary>
public sealed partial class PowderGallerySystem : EntitySystem
{
    private const int MaxPictures = 256;

    private readonly Dictionary<int, byte[]> _pictures = new();
    private int _request;

    public event Action<PowderGalleryPageEvent>? PageReceived;
    public event Action<PowderGallerySaveEvent>? SaveReceived;
    public event Action<PowderShareResult>? Shared;
    public event Action<PowderGalleryLikedEvent>? Liked;
    public event Action<int>? Removed;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<PowderGalleryPageEvent>(OnPage);
        SubscribeNetworkEvent<PowderGalleryThumbnailEvent>(OnThumbnail);
        SubscribeNetworkEvent<PowderGallerySaveEvent>(ev => SaveReceived?.Invoke(ev));
        SubscribeNetworkEvent<PowderGalleryShareResultEvent>(ev => Shared?.Invoke(ev.Result));
        SubscribeNetworkEvent<PowderGalleryLikedEvent>(ev => Liked?.Invoke(ev));
        SubscribeNetworkEvent<PowderGalleryRemovedEvent>(ev => Removed?.Invoke(ev.Id));
    }

    /// <summary>The system while connected to a server, or null on the main menu.</summary>
    public static PowderGallerySystem? Find(IBaseClient client, IEntitySystemManager systems)
    {
        return client.RunLevel is ClientRunLevel.Connected or ClientRunLevel.InGame
               && systems.TryGetEntitySystem<PowderGallerySystem>(out var gallery)
            ? gallery
            : null;
    }

    /// <summary>Asks for a page. Only the answer to the newest request is passed on.</summary>
    public void Request(PowderGallerySort sort, string search, int page)
    {
        RaiseNetworkEvent(new PowderGalleryRequestEvent(++_request, sort, search, page));
    }

    public void Open(int id) => RaiseNetworkEvent(new PowderGalleryOpenEvent(id));

    public void Share(string title, string description, PowderToyShot shot)
    {
        RaiseNetworkEvent(new PowderGalleryShareEvent(title, description, shot.Particles, shot.Save,
            PowderGalleryRules.PackThumbnail(shot.Picture)));
    }

    public void SetLiked(int id, bool liked) => RaiseNetworkEvent(new PowderGalleryLikeEvent(id, liked));

    public void Remove(int id) => RaiseNetworkEvent(new PowderGalleryRemoveEvent(id));

    /// <summary>A creation's small picture as red, green and blue bytes, once it has arrived.</summary>
    public bool TryGetPicture(int id, out byte[] picture) => _pictures.TryGetValue(id, out picture!);

    private void OnPage(PowderGalleryPageEvent ev)
    {
        if (ev.Request != _request)
            return;

        if (_pictures.Count > MaxPictures)
            _pictures.Clear();

        var missing = new List<int>();
        foreach (var entry in ev.Entries)
        {
            if (!_pictures.ContainsKey(entry.Id))
                missing.Add(entry.Id);
        }

        if (missing.Count > 0)
            RaiseNetworkEvent(new PowderGalleryThumbnailRequestEvent(missing));

        PageReceived?.Invoke(ev);
    }

    private void OnThumbnail(PowderGalleryThumbnailEvent ev)
    {
        if (PowderGalleryRules.UnpackThumbnail(ev.Thumbnail) is { } picture)
            _pictures[ev.Id] = picture;
    }
}
