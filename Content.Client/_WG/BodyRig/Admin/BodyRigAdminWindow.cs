using System.Numerics;
using System.Threading;
using Content.Client._WG.CharacterStudio;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.BodyRig;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Client._WG.BodyRig.Admin;

/// <summary>
/// The admin library: the bodies and parts players save and share. The one picked is shown from every side and part
/// by part, as a part can hide behind others, and can be taken out of the shared library or blocked.
/// </summary>
public sealed partial class BodyRigAdminWindow : CustomMarkingWindow
{
    private const float ListWidth = 470;
    private const float FacingSize = 64;
    private const float LargeFacingSize = 104;

    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(400);

    /// <summary>What parts of the skin's and the eyes' colour are shown in, as the picture is of no character.</summary>
    private static readonly Color Skin = Color.FromHex("#c99b7b");

    private static readonly Color Eyes = Color.FromHex("#3b5f8a");

    [Dependency] private IClyde _clyde = default!;

    private readonly CancellationTokenSource _closed = new();

    /// <summary>What the server sent of what was listed so far; null for art that can't be read.</summary>
    private readonly Dictionary<string, BodyRigData?> _bodies = new();

    private readonly Dictionary<string, OwnedTexture> _pictures = new();
    private readonly List<OwnedTexture> _detail = new();

    private readonly Button _parts;
    private readonly Button _whole;
    private readonly OptionButton _filter;
    private readonly LineEdit _search;
    private readonly BoxContainer _list;
    private readonly BoxContainer _picked;
    private readonly Label _note;
    private readonly Button _newer;
    private readonly Button _older;

    private BodyRigAdminEuiState _state = new();
    private string? _hash;
    private Guid _owner;
    private int _searches;

    /// <summary>What the details show, so they are only made anew when that changes.</summary>
    private (BodyRigAdminRow? Row, bool Here, BodyRigData? Body)? _detailed;

    /// <summary>Asks for a page.</summary>
    public event Action<BodyRigAdminFilter, bool, string, int>? OnSearch;

    /// <summary>Does something about a body or part, or its player.</summary>
    public event Action<BodyRigAdminAction, BodyRigAdminRow>? OnAct;

    public BodyRigAdminWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("wg-body-rig-admin-title");
        MinSize = SetSize = new Vector2(1000, 690);

        var group = new ButtonGroup();
        _parts = Tab("wg-body-rig-admin-parts", group, true);
        _whole = Tab("wg-body-rig-admin-bodies", group, false);
        _filter = new OptionButton();
        foreach (var filter in Enum.GetValues<BodyRigAdminFilter>())
        {
            _filter.AddItem(Loc.GetString($"wg-body-rig-admin-filter-{filter.ToString().ToLowerInvariant()}"), (int) filter);
        }

        _filter.OnItemSelected += args =>
        {
            _filter.SelectId(args.Id);
            Ask(0);
        };
        _search = new LineEdit { PlaceHolder = Loc.GetString("wg-body-rig-admin-search"), HorizontalExpand = true };
        _search.OnTextChanged += _ =>
        {
            var search = ++_searches;
            Timer.Spawn(SearchDelay, () =>
            {
                if (search == _searches)
                    Ask(0);
            }, _closed.Token);
        };
        var refresh = new Button { Text = Loc.GetString("wg-body-rig-admin-refresh") };
        refresh.OnPressed += _ => Ask(_state.Page);

        _list = Column();
        _picked = Column();
        _note = new Label { ClipText = true, HorizontalExpand = true, StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel } };
        _newer = new Button { Text = Loc.GetString("wg-body-rig-admin-newer") };
        _newer.OnPressed += _ => Ask(_state.Page - 1);
        _older = new Button { Text = Loc.GetString("wg-body-rig-admin-older") };
        _older.OnPressed += _ => Ask(_state.Page + 1);

        var list = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, SetWidth = ListWidth, Children = { _list } };
        var picked = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true, Children = { _picked } };
        Contents.AddChild(Column(
            Row(_parts, _whole, _filter, _search, refresh),
            new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Horizontal,
                SeparationOverride = 8,
                VerticalExpand = true,
                Children = { list, picked },
            },
            Row(_note, _newer, _older)));

        OnClose += Shutdown;
        Fill();
    }

    /// <summary>How many bodies or parts are listed.</summary>
    public int Count => _list.ChildCount;

    private BodyRigAdminFilter Filter => (BodyRigAdminFilter) _filter.SelectedId;

    /// <summary>What is picked, as it is now.</summary>
    private BodyRigAdminRow? Current => _state.Rows.Find(row => row.Hash == _hash && row.Owner == _owner);

    private Button Tab(string loc, ButtonGroup group, bool pressed)
    {
        var tab = new Button
        {
            Text = Loc.GetString(loc),
            ToggleMode = true,
            Group = group,
            Pressed = pressed,
            StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
        };
        tab.OnPressed += _ => Ask(0);
        return tab;
    }

    private void Ask(int page)
    {
        _searches++;
        OnSearch?.Invoke(Filter, _parts.Pressed, _search.Text, page);
    }

    private void Shutdown()
    {
        _closed.Cancel();
        _list.RemoveAllChildren();
        ClearPicked();
        foreach (var picture in _pictures.Values)
        {
            picture.Dispose();
        }

        _pictures.Clear();
        _bodies.Clear();
    }

    public void SetState(BodyRigAdminEuiState state)
    {
        if (_closed.IsCancellationRequested)
            return;

        // What is listed stays until the next page is here, so nothing jumps while something is done about a row.
        var rows = state.Loading ? _state.Rows : state.Rows;
        _state = state;
        _state.Rows = rows;

        // The server sends what left the page again if it is back on one.
        if (!state.Loading)
        {
            foreach (var gone in _bodies.Keys)
            {
                if (!rows.Exists(row => row.Hash == gone))
                    _bodies.Remove(gone);
            }
        }

        Fill();
    }

    public void SetArt(string hash, byte[]? data)
    {
        if (_closed.IsCancellationRequested)
            return;

        var body = BodyRigCodec.Decode(data, BodyRigPixels.Read);
        var limits = BodyRigRules.Limits.Widest;
        if (body != null && BodyRigRules.Validate(body, limits with { Loose = BodyRigRules.Count(body, BodyRigKind.Torso) == 0 }) != null)
            body = null;

        _bodies[hash] = body;
        if (_state.Rows.Exists(row => row.Hash == hash))
            Fill();
    }

    /// <summary>Shows one of those listed on the right.</summary>
    public void Pick(BodyRigAdminRow row)
    {
        _hash = row.Hash;
        _owner = row.Owner;
        Fill();
    }

    private void Fill()
    {
        _list.RemoveAllChildren();
        foreach (var row in _state.Rows)
        {
            _list.AddChild(Card(row));
        }

        foreach (var (hash, picture) in _pictures)
        {
            if (_state.Rows.Exists(row => row.Hash == hash))
                continue;

            picture.Dispose();
            _pictures.Remove(hash);
        }

        _note.Text = _state.Error is { } error ? Loc.GetString(error)
            : _state.Loading ? Loc.GetString("wg-body-rig-admin-loading")
            : _state.Rows.Count == 0 ? Loc.GetString("wg-body-rig-admin-none")
            : Loc.GetString("wg-body-rig-admin-page", ("page", _state.Page + 1));
        _newer.Disabled = _state.Page == 0;
        _older.Disabled = !_state.More;
        FillPicked();
    }

    private Control Card(BodyRigAdminRow row)
    {
        var button = new ContainerButton
        {
            ToggleMode = true,
            Pressed = row.Hash == _hash && row.Owner == _owner,
            StyleClasses = { StyleWolfgate.StyleClassCreatorSlot },
        };
        button.OnPressed += _ => Pick(row);
        button.AddChild(Column(
            new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Horizontal,
                SeparationOverride = 8,
                Children =
                {
                    Picture(ListPicture(row.Hash), FacingSize),
                    Column(Text(NameOf(row), StyleWolfgate.StyleClassCreatorCardTitle), Text(By(row)), Text(States(row))),
                },
            }));
        return button;
    }

    private Texture? ListPicture(string hash)
    {
        if (_pictures.TryGetValue(hash, out var picture))
            return picture;

        if (_bodies.GetValueOrDefault(hash) is not { } body)
            return null;

        return _pictures[hash] = StudioThumbnail.MakeFacings(_clyde, body, null, Skin, Eyes);
    }

    private void ClearPicked()
    {
        _picked.RemoveAllChildren();
        foreach (var texture in _detail)
        {
            texture.Dispose();
        }

        _detail.Clear();
        _detailed = null;
    }

    private void FillPicked()
    {
        var current = Current;
        BodyRigData? known = null;
        var here = current != null && _bodies.TryGetValue(current.Hash, out known);
        if (_detailed == (current, here, known))
            return;

        ClearPicked();
        _detailed = (current, here, known);
        if (current is not { } row)
        {
            _picked.AddChild(Text(Loc.GetString("wg-body-rig-admin-pick")));
            return;
        }

        var hash = new LineEdit { Text = row.Hash, Editable = false };
        _picked.AddChild(Text(NameOf(row), StyleWolfgate.StyleClassCreatorHeading));
        _picked.AddChild(Text(By(row)));
        _picked.AddChild(Text(Loc.GetString("wg-body-rig-admin-use", ("kept", row.Kept), ("worn", row.Worn))));
        _picked.AddChild(Text(States(row)));
        _picked.AddChild(hash);
        _picked.AddChild(Row(
            row.Unlisted ? Act("list", BodyRigAdminAction.List, row, false) : Act("unlist", BodyRigAdminAction.Unlist, row, false),
            row.Blocked ? Act("unblock-art", BodyRigAdminAction.Unblock, row, false) : Act("block-art", BodyRigAdminAction.Block, row, true),
            row.Banned ? Act("unban", BodyRigAdminAction.Unban, row, false) : Act("ban", BodyRigAdminAction.Ban, row, true)));

        if (!here)
        {
            _picked.AddChild(Text(Loc.GetString("wg-body-rig-admin-loading")));
            return;
        }

        if (known is not { } body)
        {
            _picked.AddChild(Text(Loc.GetString("wg-body-rig-admin-missing")));
            return;
        }

        _picked.AddChild(Text(Loc.GetString("wg-body-rig-admin-whole"), StyleWolfgate.StyleClassCreatorCardTitle));
        _picked.AddChild(Detail(body, null));
        foreach (var animation in body.Animations)
        {
            for (var i = 0; i < animation.Frames.Count; i++)
            {
                AddFrame(body, animation, i);
            }
        }

        for (var i = 0; i < body.Parts.Count; i++)
        {
            var part = body.Parts[i];
            var kind = Loc.GetString($"wg-character-studio-kind-{part.Kind.ToString().ToLowerInvariant()}");
            _picked.AddChild(Text(Loc.GetString("wg-body-rig-admin-part-name", ("name", part.Name), ("kind", kind)),
                StyleWolfgate.StyleClassCreatorCardTitle));
            _picked.AddChild(Detail(body, i));
        }
    }

    /// <summary>The body in a frame, and alone each part drawn anew for it, which the others could hide.</summary>
    private void AddFrame(BodyRigData body, BodyRigAnimation animation, int index)
    {
        var frame = animation.Frames[index];
        var gait = animation.Gait == BodyRigGait.Run ? "run" : "walk";
        var name = BodyRigRules.IsNamed(animation.Trigger) ? animation.Name : Loc.GetString($"wg-body-rig-admin-{gait}");
        if (animation.Pose >= 0 && body.Animation(BodyRigTrigger.Pose, animation.Pose) is { } pose)
            name = Loc.GetString($"wg-body-rig-admin-pose-{gait}", ("name", pose.Name));

        var posed = BodyRigPose.Apply(body, frame);
        _picked.AddChild(Text(Loc.GetString("wg-body-rig-admin-frame", ("animation", name), ("number", index + 1)), StyleWolfgate.StyleClassCreatorCardTitle));
        _picked.AddChild(Detail(posed, null));
        foreach (var part in frame.Parts)
        {
            if (part.Pixels == null)
                continue;

            _picked.AddChild(Text(Loc.GetString("wg-body-rig-admin-frame-part", ("animation", name), ("number", index + 1), ("name", body.Parts[part.Part].Name))));
            _picked.AddChild(Detail(posed, part.Part));
        }
    }

    private Control Detail(BodyRigData body, int? part)
    {
        var texture = StudioThumbnail.MakeFacings(_clyde, body, part, Skin, Eyes);
        _detail.Add(texture);
        return Picture(texture, LargeFacingSize);
    }

    /// <summary>A button that does something about what is picked, at the second press when it goes far.</summary>
    private Button Act(string loc, BodyRigAdminAction action, BodyRigAdminRow row, bool sure)
    {
        var text = Loc.GetString($"wg-body-rig-admin-{loc}");
        var tooltip = Loc.GetString($"wg-body-rig-admin-{loc}-tooltip", ("player", Player(row)));
        if (!sure)
        {
            var button = new Button { Text = text, ToolTip = tooltip };
            button.OnPressed += _ => OnAct?.Invoke(action, row);
            return button;
        }

        var confirm = new ConfirmButton
        {
            Text = text,
            ToolTip = tooltip,
            ConfirmationText = Loc.GetString("wg-body-rig-admin-sure"),
            StyleClasses = { StyleBase.ButtonCaution },
        };
        confirm.OnPressed += _ => OnAct?.Invoke(action, row);
        return confirm;
    }

    private static string NameOf(BodyRigAdminRow row)
    {
        return row.Name.Length > 0 ? row.Name : Loc.GetString("wg-body-rig-admin-unnamed");
    }

    private static string Player(BodyRigAdminRow row)
    {
        return row.OwnerName.Length > 0 ? row.OwnerName : row.Owner.ToString();
    }

    private static string By(BodyRigAdminRow row)
    {
        return Loc.GetString(row.Banned ? "wg-body-rig-admin-by-banned" : "wg-body-rig-admin-by",
            ("player", Player(row)), ("time", row.Time.ToString("yyyy-MM-dd HH:mm")));
    }

    private static string States(BodyRigAdminRow row)
    {
        var states = new List<string>();
        if (row.Shared)
            states.Add(Loc.GetString("wg-body-rig-admin-state-shared"));

        if (row.Unlisted)
            states.Add(Loc.GetString("wg-body-rig-admin-state-unlisted"));

        if (row.Blocked)
            states.Add(Loc.GetString("wg-body-rig-admin-state-blocked"));

        return string.Join(", ", states);
    }

    private static Label Text(string text, string style = StyleWolfgate.StyleClassCreatorFieldLabel)
    {
        return new Label { Text = text, ClipText = true, ToolTip = text.Length > 0 ? text : null, HorizontalExpand = true, StyleClasses = { style } };
    }

    /// <summary>The four facings of a picture side by side.</summary>
    private static Control Picture(Texture? texture, float facing)
    {
        return new TextureRect
        {
            Texture = texture,
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            CanShrink = true,
            SetSize = new Vector2(facing * BodyRigRules.Facings, facing),
            HorizontalAlignment = HAlignment.Left,
        };
    }

    private static BoxContainer Row(params Control[] children)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        foreach (var child in children)
        {
            row.AddChild(child);
        }

        return row;
    }

    private static BoxContainer Column(params Control[] children)
    {
        var column = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            HorizontalExpand = true,
        };
        foreach (var child in children)
        {
            column.AddChild(child);
        }

        return column;
    }
}
