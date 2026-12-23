using System.Numerics;
using Content.Shared._WG.PowderToy;
using Robust.Client;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;

namespace Content.Client._WG.PowderToy;

/// <summary>Names a copy of the screen and shares it to the gallery.</summary>
public sealed partial class PowderShareWindow : DefaultWindow
{
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IPlayerManager _players = default!;

    private readonly PowderToyWindow _game;
    private readonly PowderGalleryPicture _picture = new()
    {
        SetSize = new Vector2(306, 192),
        HorizontalAlignment = HAlignment.Center,
    };

    private readonly LineEdit _title;
    private readonly LineEdit _description;
    private readonly RichTextLabel _status = new();
    private readonly PowderToyButton _share;
    private readonly PowderGallerySystem? _gallery;
    private PowderToyShot? _shot;

    // Set by the simulation's worker, under the lock.
    private readonly object _lock = new();
    private PowderToyShot? _captured;
    private bool _sending;

    public PowderShareWindow(PowderToyWindow game, PowderToyStyle style)
    {
        IoCManager.InjectDependencies(this);
        _game = game;
        Title = Loc.GetString("wg-powder-share-title");
        SetSize = new Vector2(400, 460);
        MinSize = SetSize;
        Resizable = false;

        _title = new LineEdit
        {
            PlaceHolder = Loc.GetString("wg-powder-share-name"),
            IsValid = text => text.Length <= PowderGalleryRules.MaxTitle,
        };
        _description = new LineEdit
        {
            PlaceHolder = Loc.GetString("wg-powder-share-description"),
            IsValid = text => text.Length <= PowderGalleryRules.MaxDescription,
        };
        _share = new PowderToyButton("share-nodes", Loc.GetString("wg-powder-share-send")) { HorizontalAlignment = HAlignment.Right };
        _share.OnPressed += _ => Send();

        var note = new RichTextLabel();
        note.SetMessage(Loc.GetString("wg-powder-share-note", ("name", _players.LocalSession?.Name ?? string.Empty)),
            defaultColor: style.Skin.TextMuted);
        note.Visible = _players.LocalSession != null;
        _status.VerticalExpand = true;
        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Children = { _picture, _title, _description, note, _status, _share },
        });

        _gallery = PowderGallerySystem.Find(_client, _systems);
        if (_gallery == null)
            Say("wg-powder-gallery-offline");
        else if (_game.Screen.HasFailed)
            Say("wg-powder-share-stopped");
        else if (_game.Screen.Empty || _game.Screen.Session is not { } session)
            Say("wg-powder-share-empty");
        else
            session.Capture(Keep);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        if (_gallery != null)
            _gallery.Shared += OnShared;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_gallery != null)
            _gallery.Shared -= OnShared;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_shot == null && Take() is { } shot)
        {
            _shot = shot;
            _picture.Given = _shot.Picture;
            if (_shot.Save.Length > PowderGalleryRules.MaxSaveBytes)
                Say("wg-powder-share-too-big");
        }

        _share.Disabled = _sending || _shot == null || _shot.Save.Length > PowderGalleryRules.MaxSaveBytes
                          || PowderGalleryRules.Clean(_title.Text, PowderGalleryRules.MaxTitle).Length == 0
                          || PowderGallerySystem.Find(_client, _systems) != _gallery;
    }

    private void Keep(PowderToyShot shot)
    {
        lock (_lock)
        {
            _captured = shot;
        }
    }

    private PowderToyShot? Take()
    {
        lock (_lock)
        {
            return _captured;
        }
    }

    private void Send()
    {
        if (_shot == null)
            return;

        _sending = true;
        Say("wg-powder-share-sending");
        _gallery?.Share(_title.Text, _description.Text, _shot);
    }

    private void OnShared(PowderShareResult result)
    {
        if (!_sending)
            return;

        _sending = false;
        if (result != PowderShareResult.Shared)
        {
            Say($"wg-powder-share-result-{result.ToString().ToLowerInvariant()}");
            return;
        }

        Close();
        _game.OpenGallery(PowderGallerySort.Yours);
    }

    private void Say(string key) => _status.SetMessage(Loc.GetString(key));
}
