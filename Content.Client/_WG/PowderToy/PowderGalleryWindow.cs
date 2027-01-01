using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.PowderToy.Engine;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Administration.Managers;
using Content.Client.Stylesheets;
using Content.Shared._WG.PowderToy;
using Content.Shared.Administration;
using Robust.Client;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Graphics;
using Robust.Shared.Timing;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.PowderToy;

/// <summary>The shared gallery: search what players have made, give it a +1 and open it.</summary>
public sealed partial class PowderGalleryWindow : DefaultWindow
{
    private const float DetailWidth = 254;
    private const float SearchSeconds = 0.3f;

    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IEntitySystemManager _systems = default!;

    private readonly PowderToyWindow _game;
    private readonly PowderToyStyle _style;
    private readonly LineEdit _search;
    private readonly List<BaseButton> _sorts = new();
    private readonly WrapContainer _cards = new() { SeparationOverride = 6, CrossSeparationOverride = 6 };
    private readonly Label _message;
    private readonly Label _status;
    private readonly Label _pageText;
    private readonly PowderToyButton _back;
    private readonly PowderToyButton _next;

    private readonly BoxContainer _detail;
    private readonly PowderGalleryPicture _picture = new() { SetSize = new Vector2(230, 144) };
    private readonly RichTextLabel _title = new();
    private readonly Label _author;
    private readonly Label _facts;
    private readonly RichTextLabel _description = new() { VerticalAlignment = VAlignment.Top };
    private readonly PowderToyButton _like;
    private readonly Label _likes;
    private readonly Button _open;
    private readonly WGWarnButton _openOver;
    private readonly WGWarnButton _remove;

    private PowderGallerySystem? _gallery;
    private List<PowderGalleryEntry> _entries = new();
    private PowderGallerySort _sort = PowderGallerySort.Top;
    private int _selected = -1;
    private int? _opening;

    // Saves that were read on another thread, since a large one would hold up the client.
    private readonly Queue<(PowderGallerySaveEvent Event, PowderSnapshot? Save)> _read = new();
    private int _page;
    private int _pages = 1;
    private float? _untilSearch;

    public PowderGalleryWindow(PowderToyWindow game, PowderToyStyle style)
    {
        IoCManager.InjectDependencies(this);
        _game = game;
        _style = style;
        Title = Loc.GetString("wg-powder-gallery-title");
        MinSize = new Vector2(620, 440);
        var room = UserInterfaceManager.WindowRoot.Size;
        SetSize = room.X > 0 ? Vector2.Max(MinSize, Vector2.Min(new Vector2(976, 640), room)) : new Vector2(976, 640);

        _search = new LineEdit { PlaceHolder = Loc.GetString("wg-powder-gallery-search"), HorizontalExpand = true };
        _search.OnTextChanged += _ => _untilSearch = SearchSeconds;
        var icon = WGFontAwesome.Label("magnifying-glass", 10);
        icon.FontColorOverride = style.Skin.TextMuted;
        var top = Row(8, icon, _search);
        foreach (var sort in Enum.GetValues<PowderGallerySort>())
        {
            var button = new Button
            {
                Text = Loc.GetString($"wg-powder-gallery-sort-{sort.ToString().ToLowerInvariant()}"),
                ToggleMode = true,
                Pressed = sort == _sort,
            };
            button.OnPressed += _ => Show(sort);
            _sorts.Add(button);
            top.AddChild(button);
        }

        _message = style.Muted(string.Empty);
        _message.HorizontalAlignment = HAlignment.Center;
        _message.VerticalAlignment = VAlignment.Center;
        var list = new Control
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            Children =
            {
                new ScrollContainer { HScrollEnabled = false, Children = { _cards } },
                _message,
            },
        };

        _author = style.Muted(string.Empty);
        _facts = style.Muted(string.Empty, true);
        _likes = style.Muted(string.Empty);
        _like = new PowderToyButton("thumbs-up", Loc.GetString("wg-powder-gallery-like")) { ToggleMode = true };
        _like.OnToggled += args => _gallery?.SetLiked(_selected, args.Pressed);
        _open = new Button { Text = Loc.GetString("wg-powder-gallery-open") };
        _open.OnPressed += _ => OpenSelected();
        _openOver = new WGWarnButton
        {
            Text = Loc.GetString("wg-powder-gallery-open"),
            Warning = Loc.GetString("wg-powder-gallery-open-warning"),
        };
        _openOver.OnConfirmed += _ => OpenSelected();
        _remove = new WGWarnButton();
        _remove.OnConfirmed += _ => _gallery?.Remove(_selected);
        _detail = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Children =
            {
                _picture, _title, _author, _facts,
                new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, Children = { _description } },
                Row(10, _like, _likes), _open, _openOver, _remove,
            },
        };
        var middle = Row(8, list, new PanelContainer
        {
            SetWidth = DetailWidth,
            PanelOverride = style.Panel(style.Skin.Ink, style.Skin.EdgeSoft, 10),
            Children = { _detail },
        });
        middle.VerticalExpand = true;

        _status = style.Muted(string.Empty);
        _status.HorizontalExpand = true;
        _status.ClipText = true;
        _pageText = style.Muted(string.Empty);
        _back = PageButton("chevron-left", "wg-powder-gallery-back", -1);
        _next = PageButton("chevron-right", "wg-powder-gallery-next", 1);

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Children = { top, middle, Row(8, _status, _back, _pageText, _next) },
        });
        Select(-1);
        ShowPages();
    }

    /// <summary>Lists creations in another order, from the first page.</summary>
    public void Show(PowderGallerySort sort)
    {
        _sort = sort;
        PowderToyWindow.PressOnly(_sorts, (int) sort);
        _page = 0;
        Request();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        Connect();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        Disconnect();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        // A server can be joined or left while the window is open.
        if ((PowderGallerySystem.Find(_client, _systems) != null) != (_gallery != null))
        {
            Disconnect();
            Connect();
        }

        _open.Visible = _game.Screen.Empty;
        _openOver.Visible = !_open.Visible;
        OpenRead();

        if (_untilSearch is not { } left)
            return;

        _untilSearch = left - args.DeltaSeconds;
        if (_untilSearch > 0)
            return;

        _untilSearch = null;
        _page = 0;
        Request();
    }

    private void Connect()
    {
        _gallery = PowderGallerySystem.Find(_client, _systems);
        if (_gallery == null)
        {
            ShowEntries(new List<PowderGalleryEntry>(), Loc.GetString("wg-powder-gallery-offline"));
            return;
        }

        _gallery.PageReceived += OnPage;
        _gallery.SaveReceived += OnSave;
        _gallery.Liked += OnLiked;
        _gallery.Removed += OnRemoved;
        Request();
    }

    private void Disconnect()
    {
        if (_gallery == null)
            return;

        _gallery.PageReceived -= OnPage;
        _gallery.SaveReceived -= OnSave;
        _gallery.Liked -= OnLiked;
        _gallery.Removed -= OnRemoved;
        _gallery = null;
    }

    private void Request() => _gallery?.Request(_sort, _search.Text, _page);

    private void OnPage(PowderGalleryPageEvent ev)
    {
        _page = ev.Page;
        _pages = ev.Pages;
        var searching = _search.Text.Trim().Length > 0;
        var empty = !ev.Available ? "wg-powder-gallery-unavailable"
            : searching ? "wg-powder-gallery-none-found"
            : _sort == PowderGallerySort.Yours ? "wg-powder-gallery-none-yours"
            : "wg-powder-gallery-none";
        ShowEntries(ev.Entries, ev.Entries.Count == 0 ? Loc.GetString(empty) : string.Empty);
        _status.Text = ev.Available ? Loc.GetString("wg-powder-gallery-total", ("count", ev.Total)) : string.Empty;
    }

    private void ShowEntries(List<PowderGalleryEntry> entries, string message)
    {
        _entries = entries;
        _message.Text = message;
        _cards.RemoveAllChildren();
        foreach (var entry in entries)
        {
            var card = new PowderGalleryCard(_style, entry);
            card.OnPressed += _ => Select(entry.Id);
            _cards.AddChild(card);
        }

        Select(entries.Any(e => e.Id == _selected) ? _selected : entries.FirstOrDefault()?.Id ?? -1);
        ShowPages();
    }

    private void ShowPages()
    {
        _pageText.Text = Loc.GetString("wg-powder-gallery-page", ("page", _page + 1), ("pages", _pages));
        _back.Disabled = _page <= 0;
        _next.Disabled = _page >= _pages - 1;
    }

    private void Select(int id)
    {
        _selected = id;
        foreach (var card in _cards.Children.OfType<PowderGalleryCard>())
        {
            card.Pressed = card.Entry.Id == id;
        }

        var entry = _entries.FirstOrDefault(e => e.Id == id);
        _detail.Visible = entry != null;
        if (entry == null)
            return;

        _picture.Creation = id;
        _title.SetMessage(entry.Title, defaultColor: _style.Skin.Accent);
        _author.Text = Loc.GetString("wg-powder-gallery-author", ("author", entry.Author));
        _facts.Text = Loc.GetString("wg-powder-gallery-facts",
            ("particles", entry.Particles.ToString("N0")),
            ("date", entry.CreatedAt.ToLocalTime().ToString("d MMM yyyy", CultureInfo.CurrentCulture)));
        _description.SetMessage(entry.Description, defaultColor: _style.Skin.TextMuted);
        _like.Pressed = entry.Liked;
        _like.Disabled = entry.Mine;
        _like.ToolTip = Loc.GetString(entry.Mine ? "wg-powder-gallery-like-own" : entry.Liked ? "wg-powder-gallery-like-back" : "wg-powder-gallery-like-tip");
        _likes.Text = Loc.GetString("wg-powder-gallery-likes", ("count", entry.Likes));

        _remove.Disarm();
        _remove.Visible = entry.Mine || _admin.HasFlag(AdminFlags.Moderator);
        _remove.Text = Loc.GetString(entry.Mine ? "wg-powder-gallery-delete" : "wg-powder-gallery-remove");
        _remove.Warning = Loc.GetString(entry.Mine ? "wg-powder-gallery-delete-warning" : "wg-powder-gallery-remove-warning", ("id", id));
    }

    private void OpenSelected()
    {
        _status.Text = Loc.GetString("wg-powder-gallery-opening");
        _opening = _selected;
        _gallery?.Open(_selected);
    }

    private void OnSave(PowderGallerySaveEvent ev)
    {
        // Not asked for here, or no longer the newest one asked for.
        if (ev.Id != _opening)
            return;

        if (ev.Save is not { } file)
        {
            _opening = null;
            _status.Text = Loc.GetString("wg-powder-gallery-open-failed");
            return;
        }

        Task.Run(() =>
        {
            var save = PowderSave.Read(file);
            lock (_read)
            {
                _read.Enqueue((ev, save));
            }
        });
    }

    /// <summary>Opens the creation asked for, once its save has been read.</summary>
    private void OpenRead()
    {
        (PowderGallerySaveEvent Event, PowderSnapshot? Save) read;
        lock (_read)
        {
            if (!_read.TryDequeue(out read))
                return;
        }

        if (read.Event.Id != _opening)
            return;

        _opening = null;
        if (read.Save is not { } save)
        {
            _status.Text = Loc.GetString("wg-powder-gallery-open-damaged");
            return;
        }

        _status.Text = Loc.GetString("wg-powder-gallery-opened", ("title", read.Event.Title));

        // This runs while the windows are being updated, when their order can't change.
        UserInterfaceManager.DeferAction(() => _game.OpenCreation(save));
    }

    private void OnLiked(PowderGalleryLikedEvent ev)
    {
        var index = _entries.FindIndex(e => e.Id == ev.Id);
        if (index < 0)
            return;

        _entries[index] = _entries[index] with { Likes = ev.Likes, Liked = ev.Liked };
        foreach (var card in _cards.Children.OfType<PowderGalleryCard>())
        {
            if (card.Entry.Id == ev.Id)
                card.Set(_entries[index]);
        }

        if (_selected == ev.Id)
            Select(ev.Id);
    }

    private void OnRemoved(int id)
    {
        _status.Text = Loc.GetString("wg-powder-gallery-gone");
        Request();
    }

    private PowderToyButton PageButton(string icon, string tip, int by)
    {
        var button = new PowderToyButton(icon, string.Empty) { ToolTip = Loc.GetString(tip) };
        button.Caption.Visible = false;
        button.OnPressed += _ =>
        {
            _page += by;
            Request();
        };
        return button;
    }

    private static BoxContainer Row(int separation, params Control[] children)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = separation };
        foreach (var child in children)
        {
            row.AddChild(child);
        }

        return row;
    }
}

/// <summary>A creation in the gallery's list.</summary>
public sealed class PowderGalleryCard : ContainerButton
{
    private readonly PowderToyStyle _style;
    private readonly Label _count;
    private readonly Label _thumb = WGFontAwesome.Label("thumbs-up", 9);

    public PowderGalleryEntry Entry { get; private set; }

    public PowderGalleryCard(PowderToyStyle style, PowderGalleryEntry entry)
    {
        _style = style;
        Entry = entry;
        ToggleMode = true;
        AddStyleClass(StyleClassButton);

        // White, so that the style sheet's button colours show through it.
        var box = new StyleBoxFlat { BackgroundColor = Color.White };
        box.SetContentMarginOverride(StyleBox.Margin.All, 5);
        StyleBoxOverride = box;

        var author = style.Muted(entry.Author, true);
        author.ClipText = true;
        author.HorizontalExpand = true;
        _count = new Label { FontOverride = style.Small };
        _thumb.VerticalAlignment = VAlignment.Center;
        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 2,
            Children =
            {
                new PowderGalleryPicture
                {
                    Creation = entry.Id,
                    SetSize = new Vector2(PowderGalleryRules.ThumbnailWidth, PowderGalleryRules.ThumbnailHeight),
                },
                new Label { Text = entry.Title, ClipText = true, SetWidth = PowderGalleryRules.ThumbnailWidth },
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 4,
                    Children = { author, _thumb, _count },
                },
            },
        });
        Set(entry);
    }

    public void Set(PowderGalleryEntry entry)
    {
        Entry = entry;
        _count.Text = entry.Likes.ToString("N0");
        _thumb.FontColorOverride = entry.Liked ? _style.Skin.Accent : _style.Skin.TextMuted;
    }
}

/// <summary>A small picture: a creation's, once it has arrived, or one given to it.</summary>
public sealed partial class PowderGalleryPicture : Control
{
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntitySystemManager _systems = default!;

    private OwnedTexture? _texture;
    private int _creation = -1;
    private byte[]? _given;
    private bool _drawn;

    public PowderGalleryPicture()
    {
        IoCManager.InjectDependencies(this);
    }

    public int Creation
    {
        set
        {
            if (_creation == value)
                return;

            _creation = value;
            _drawn = false;
        }
    }

    /// <summary>Red, green and blue bytes to show instead of a creation.</summary>
    public byte[]? Given
    {
        set
        {
            _given = value;
            _drawn = false;
        }
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _texture?.Dispose();
        _texture = null;
        _drawn = false;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_drawn)
            return;

        var picture = _given;
        if (picture == null && (PowderGallerySystem.Find(_client, _systems) is not { } gallery || !gallery.TryGetPicture(_creation, out picture)))
            return;

        var pixels = new Rgba32[PowderGalleryRules.ThumbnailWidth * PowderGalleryRules.ThumbnailHeight];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Rgba32(picture[i * 3], picture[i * 3 + 1], picture[i * 3 + 2], 255);
        }

        var size = new Vector2i(PowderGalleryRules.ThumbnailWidth, PowderGalleryRules.ThumbnailHeight);
        _texture ??= _clyde.CreateBlankTexture<Rgba32>(size, "powder-toy-gallery", TextureLoadParameters.Default with
        {
            SampleParameters = new TextureSampleParameters { Filter = true },
        });
        _texture.SetSubImage<Rgba32>(Vector2i.Zero, size, pixels);
        _drawn = true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        handle.DrawRect(PixelSizeBox, Color.Black);
        if (_drawn && _texture != null)
            handle.DrawTextureRect(_texture, PixelSizeBox);
    }
}
