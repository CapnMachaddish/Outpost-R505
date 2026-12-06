using System.Linq;
using System.Numerics;
using System.Threading;
using Content.Client._WG.BodyRig;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Client.Administration.Managers;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.BodyRig;
using Robust.Client.Console;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>What the library window lists.</summary>
public enum StudioLibraryTab : byte
{
    MyBodies,
    MyParts,
    Bodies,
    Parts,
}

/// <summary>
/// The studio's library: the player's own bodies and parts, and those other players share, each with a picture, to
/// open, to keep or to add to the body open in the studio.
/// </summary>
public sealed partial class StudioLibraryWindow : CustomMarkingWindow
{
    private const int Columns = 4;
    private const float TileWidth = 196;
    private const float PictureSize = 128;
    private const string BlockCommand = "bodyrigblock";
    private const string AdminCommand = "bodyriglibrary";

    /// <summary>How long after the search text changes the server is asked.</summary>
    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(400);

    /// <summary>How long the server has to answer, which it doesn't when asked too much, and how often it is asked again.</summary>
    private static readonly TimeSpan AnswerDelay = TimeSpan.FromSeconds(3);

    private const int MaxAsked = 4;

    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IClientConsoleHost _console = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entMan = default!;

    private readonly BodyRigSystem _bodies;
    private readonly int? _slot;
    private readonly Color _skin;
    private readonly Color _eyes;
    private readonly CancellationTokenSource _closed = new();
    private readonly Dictionary<string, OwnedTexture> _pictures = new();

    /// <summary>What is listed, whether it is here yet or not.</summary>
    private readonly HashSet<string> _shown = new();

    /// <summary>Other players' bodies and parts that are only here to be looked at.</summary>
    private readonly HashSet<string> _visited = new();

    private readonly Button[] _tabs = new Button[Enum.GetValues<StudioLibraryTab>().Length];
    private readonly LineEdit _search;
    private readonly GridContainer _grid;
    private readonly Label _note;
    private readonly Button _before;
    private readonly Button _after;

    private StudioLibraryTab _tab;
    private int _page;
    private int _searches;
    private int _asked;
    private bool _fillDue;

    /// <summary>The entry whose Delete was pressed once and waits for a second press.</summary>
    private int _confirmingDelete;

    /// <summary>The page shown of what players share, or null until it arrives.</summary>
    private BodyRigSharedEvent? _shared;

    /// <summary>Opens one of the player's bodies.</summary>
    public Action<BodyRigEntry>? OnOpenOwn;

    /// <summary>Opens another player's body, by its name, as a new one.</summary>
    public Action<BodyRigData, string>? OnOpenShared;

    /// <summary>Adds a part, by its name, to the body open in the studio.</summary>
    public Action<BodyRigData, string>? OnAdd;

    /// <summary>Keeps another player's body, or part when true, in the player's library.</summary>
    public Action<BodyRigData, string, bool>? OnKeep;

    /// <summary>Writes a body or a part to a file.</summary>
    public Action<BodyRigData, string>? OnExport;

    /// <summary>Reads a body or a part from a file.</summary>
    public Action? OnImport;

    /// <param name="slot">The character slot whose bodies are listed beside those for every character.</param>
    /// <param name="skin">The skin colour the pictures have.</param>
    /// <param name="eyes">The eye colour the pictures have.</param>
    public StudioLibraryWindow(int? slot, Color skin, Color eyes)
    {
        IoCManager.InjectDependencies(this);
        _bodies = _entMan.System<BodyRigSystem>();
        _slot = slot;
        _skin = skin;
        _eyes = eyes;

        Title = Loc.GetString("wg-character-studio-browser-title");
        MinSize = SetSize = new Vector2(940, 660);

        var group = new ButtonGroup();
        var tabs = CharacterStudioWindow.Row();
        foreach (var tab in Enum.GetValues<StudioLibraryTab>())
        {
            var button = new Button
            {
                Text = Loc.GetString($"wg-character-studio-browser-{tab.ToString().ToLowerInvariant()}"),
                ToggleMode = true,
                Group = group,
                Visible = !IsShared(tab) || Sharing,
                StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
            };
            button.OnPressed += _ => Show(tab);
            _tabs[(int) tab] = button;
            tabs.AddChild(button);
        }

        _search = new LineEdit { PlaceHolder = Loc.GetString("wg-character-studio-browser-search"), HorizontalExpand = true };
        _search.OnTextChanged += _ => Search();
        var import = new Button
        {
            Text = Loc.GetString("wg-character-studio-body-import"),
            ToolTip = Loc.GetString("wg-character-studio-body-import-tooltip"),
        };
        import.OnPressed += _ => OnImport?.Invoke();

        var manage = new Button
        {
            Text = Loc.GetString("wg-character-studio-browser-manage"),
            ToolTip = Loc.GetString("wg-character-studio-browser-manage-tooltip"),
            Visible = _admin.CanCommand(AdminCommand),
        };
        manage.OnPressed += _ => _console.ExecuteCommand(AdminCommand);

        _grid = new GridContainer { Columns = Columns, HSeparationOverride = 6, VSeparationOverride = 6 };
        _note = new Label
        {
            ClipText = true,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel },
        };
        _before = new Button { Text = Loc.GetString("wg-character-studio-browser-before") };
        _before.OnPressed += _ => Turn(-1);
        _after = new Button { Text = Loc.GetString("wg-character-studio-browser-after") };
        _after.OnPressed += _ => Turn(1);

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Children =
            {
                CharacterStudioWindow.Row(tabs, _search, import, manage),
                new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, Children = { _grid } },
                CharacterStudioWindow.Row(_note, _before, _after),
            },
        });

        _bodies.LibraryUpdated += ScheduleFill;
        _bodies.BodyLoaded += OnBodyLoaded;
        _bodies.SharedReceived += OnShared;
        OnClose += Shutdown;
        _bodies.RequestLibrary();
        Show(_tab);
    }

    private bool Sharing => _cfg.GetCVar(BodyRigCVars.Sharing);

    /// <summary>How many bodies or parts are listed.</summary>
    public int Count => _grid.ChildCount;

    private void Shutdown()
    {
        _closed.Cancel();
        _bodies.LibraryUpdated -= ScheduleFill;
        _bodies.BodyLoaded -= OnBodyLoaded;
        _bodies.SharedReceived -= OnShared;
        _grid.RemoveAllChildren();
        foreach (var picture in _pictures.Values)
        {
            picture.Dispose();
        }

        _pictures.Clear();
        _bodies.Drop(_visited);
    }

    private static bool IsShared(StudioLibraryTab tab)
    {
        return tab is StudioLibraryTab.Bodies or StudioLibraryTab.Parts;
    }

    private static bool IsPart(StudioLibraryTab tab)
    {
        return tab is StudioLibraryTab.MyParts or StudioLibraryTab.Parts;
    }

    /// <summary>Lists something else.</summary>
    public void Show(StudioLibraryTab tab)
    {
        _tab = tab;
        _tabs[(int) tab].Pressed = true;
        _page = 0;
        _confirmingDelete = 0;
        Request();
    }

    private void Turn(int by)
    {
        _page = Math.Max(0, _page + by);
        Request();
    }

    /// <summary>The search text changed. The player's own are searched here, what is shared by the server.</summary>
    private void Search()
    {
        _page = 0;
        var search = ++_searches;
        if (!IsShared(_tab))
        {
            Fill();
            return;
        }

        Timer.Spawn(SearchDelay, () =>
        {
            if (search == _searches && IsShared(_tab))
                Request();
        }, _closed.Token);
    }

    /// <summary>Asks for what is to be listed, and lists what is here of it.</summary>
    private void Request()
    {
        _shared = null;
        _asked++;
        if (IsShared(_tab))
            Ask(_asked, 1);

        Fill();
    }

    /// <summary>Asks the server for the page, and again while it doesn't answer and nothing else is asked for.</summary>
    private void Ask(int asked, int times)
    {
        if (asked != _asked || _shared != null)
            return;

        _bodies.RequestShared(IsPart(_tab), _search.Text, _page);
        if (times < MaxAsked)
            Timer.Spawn(AnswerDelay, () => Ask(asked, times + 1), _closed.Token);
    }

    private void OnShared(BodyRigSharedEvent ev)
    {
        // It may answer what was asked before.
        if (!IsShared(_tab) || ev.Part != IsPart(_tab) || ev.Page != _page || ev.Search != _search.Text)
            return;

        _shared = ev;
        Fill();
    }

    private void OnBodyLoaded(string hash)
    {
        if (_shown.Contains(hash))
            ScheduleFill();
    }

    /// <summary>Lists everything again next tick, once for all that arrives together.</summary>
    private void ScheduleFill()
    {
        if (_fillDue)
            return;

        _fillDue = true;
        Timer.Spawn(TimeSpan.Zero, Fill, _closed.Token);
    }

    private void Fill()
    {
        _fillDue = false;
        var own = (_bodies.Library ?? Array.Empty<BodyRigEntry>())
            .Where(entry => entry.Part == IsPart(_tab) && entry.ListedFor(_slot))
            .Where(entry => entry.Name.Contains(_search.Text, StringComparison.CurrentCultureIgnoreCase))
            .ToList();
        var shared = _shared?.Entries ?? new List<BodyRigShared>();
        var hashes = (IsShared(_tab) ? shared.Select(entry => entry.Hash) : own.Select(entry => entry.Hash)).ToHashSet();

        // Pictures of what is still listed are kept; the rest, and what was only looked at, goes.
        _grid.RemoveAllChildren();
        foreach (var gone in _pictures.Keys.Where(hash => !hashes.Contains(hash)).ToList())
        {
            _pictures[gone].Dispose();
            _pictures.Remove(gone);
        }

        _bodies.Drop(_visited.Where(hash => !hashes.Contains(hash)));
        _visited.IntersectWith(hashes);
        _shown.Clear();
        _shown.UnionWith(hashes);

        if (IsShared(_tab))
        {
            _visited.UnionWith(hashes);
            foreach (var entry in shared)
            {
                _grid.AddChild(SharedTile(entry));
            }
        }
        else
        {
            foreach (var entry in own)
            {
                _grid.AddChild(OwnTile(entry));
            }
        }

        _note.Text = Note(own.Count, shared.Count);
        _before.Visible = _after.Visible = IsShared(_tab);
        _before.Disabled = _page == 0;
        _after.Disabled = _shared is not { More: true };
    }

    private string Note(int own, int shared)
    {
        if (IsShared(_tab))
        {
            return _shared == null ? Loc.GetString("wg-character-studio-browser-loading")
                : shared == 0 ? Loc.GetString("wg-character-studio-browser-none")
                : Loc.GetString("wg-character-studio-browser-page", ("page", _page + 1));
        }

        if (_bodies.Library is not { } library)
            return Loc.GetString("wg-character-studio-browser-loading");

        if (own == 0 && _search.Text.Length > 0)
            return Loc.GetString("wg-character-studio-browser-none");

        var part = IsPart(_tab);
        var count = library.Count(entry => entry.Part == part);
        // The limit counts every character's; those of the others aren't listed.
        var elsewhere = count - library.Count(entry => entry.Part == part && entry.ListedFor(_slot));
        return Loc.GetString(part ? "wg-character-studio-browser-parts-count"
                : elsewhere > 0 ? "wg-character-studio-browser-bodies-count-elsewhere"
                : "wg-character-studio-browser-bodies-count",
            ("count", count),
            ("elsewhere", elsewhere),
            ("limit", _cfg.GetCVar(part ? BodyRigCVars.PartLimit : BodyRigCVars.LibraryLimit)));
    }

    private Control OwnTile(BodyRigEntry entry)
    {
        var body = Get(entry.Hash);
        var main = entry.Part
            ? Action("wg-character-studio-browser-add", "wg-character-studio-browser-add-tooltip", body, rig => OnAdd?.Invoke(rig, entry.Name))
            : Action("wg-character-studio-load", "wg-character-studio-browser-open-tooltip", body, _ => OnOpenOwn?.Invoke(entry));
        main.AddStyleClass(StyleWolfgate.StyleClassCreatorPrimary);

        var share = new Button
        {
            Text = Loc.GetString(entry.Published ? "wg-character-studio-browser-published" : "wg-character-studio-browser-publish"),
            ToolTip = Loc.GetString(entry.Published
                ? "wg-character-studio-browser-published-tooltip"
                : "wg-character-studio-browser-publish-tooltip"),
            ToggleMode = true,
            Pressed = entry.Published,
            HorizontalExpand = true,
            Visible = Sharing || entry.Published,
            StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
        };
        share.OnToggled += args =>
        {
            _bodies.Publish(entry.Id, args.Pressed);
            // Shows what the server has again, should it not answer.
            Timer.Spawn(AnswerDelay, ScheduleFill, _closed.Token);
        };

        var export = new CustomMarkingIconButton("export", Loc.GetString("wg-character-studio-browser-export"), 1) { Disabled = body == null };
        export.OnPressed += _ =>
        {
            if (body != null)
                OnExport?.Invoke(body, entry.Name);
        };

        BaseButton delete;
        if (_confirmingDelete == entry.Id)
        {
            delete = new Button { Text = Loc.GetString("wg-custom-marking-library-delete-confirm"), StyleClasses = { StyleBase.ButtonCaution } };
            delete.OnPressed += _ =>
            {
                _confirmingDelete = 0;
                _bodies.Delete(entry.Id);
            };
        }
        else
        {
            delete = new CustomMarkingIconButton("trash", Loc.GetString("wg-character-studio-delete"), 1);
            delete.OnPressed += _ =>
            {
                _confirmingDelete = entry.Id;
                Fill();
            };
        }

        return Tile(entry.Hash, body, entry.Name, null, CharacterStudioWindow.Row(main, export, delete), share);
    }

    private Control SharedTile(BodyRigShared entry)
    {
        var body = Get(entry.Hash);
        var part = IsPart(_tab);
        var main = part
            ? Action("wg-character-studio-browser-add", "wg-character-studio-browser-add-tooltip", body, rig => OnAdd?.Invoke(rig, entry.Name))
            : Action("wg-character-studio-load", "wg-character-studio-browser-open-shared-tooltip", body, rig => OnOpenShared?.Invoke(rig, entry.Name));
        main.AddStyleClass(StyleWolfgate.StyleClassCreatorPrimary);
        var keep = Action("wg-character-studio-browser-keep", "wg-character-studio-browser-keep-tooltip", body,
            rig => OnKeep?.Invoke(rig, entry.Name, part));
        var row = CharacterStudioWindow.Row(main, keep);
        if (_admin.CanCommand(BlockCommand))
        {
            var block = new ConfirmButton
            {
                Text = Loc.GetString("wg-character-studio-browser-block"),
                ConfirmationText = Loc.GetString("wg-body-rig-admin-sure"),
                ToolTip = Loc.GetString("wg-character-studio-browser-block-tooltip"),
                StyleClasses = { StyleBase.ButtonCaution },
            };
            block.OnPressed += _ =>
            {
                _console.ExecuteCommand($"{BlockCommand} {entry.Hash}");
                Timer.Spawn(SearchDelay, Request, _closed.Token);
            };
            row.AddChild(block);
        }

        return Tile(entry.Hash, body, entry.Name, entry.Author, row);
    }

    /// <summary>A body or a part if it is here. Otherwise it is asked for, and listed again when it arrives.</summary>
    private BodyRigData? Get(string hash)
    {
        return _bodies.TryGetLoose(hash, out var body) ? body : null;
    }

    private static Button Action(string loc, string tooltip, BodyRigData? body, Action<BodyRigData> pressed)
    {
        var button = new Button
        {
            Text = Loc.GetString(loc),
            ToolTip = Loc.GetString(body == null ? "wg-character-studio-loading" : tooltip),
            Disabled = body == null,
            HorizontalExpand = true,
        };
        button.OnPressed += _ =>
        {
            if (body != null)
                pressed(body);
        };
        return button;
    }

    /// <summary>A picture with a name, who made it, and what can be done with it.</summary>
    private Control Tile(string hash, BodyRigData? body, string name, string? author, params Control[] actions)
    {
        if (body != null && !_pictures.ContainsKey(hash))
            _pictures[hash] = StudioThumbnail.Make(_clyde, body, _skin, _eyes);

        var column = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            SetWidth = TileWidth,
            Children =
            {
                new TextureRect
                {
                    Texture = _pictures.GetValueOrDefault(hash),
                    Stretch = TextureRect.StretchMode.KeepAspectCentered,
                    CanShrink = true,
                    SetSize = new Vector2(PictureSize, PictureSize),
                    HorizontalAlignment = HAlignment.Center,
                },
                new Label { Text = name, ToolTip = name, ClipText = true, StyleClasses = { StyleWolfgate.StyleClassCreatorCardTitle } },
            },
        };
        if (author != null)
        {
            var by = Loc.GetString("wg-character-studio-browser-author", ("author", author));
            column.AddChild(new Label { Text = by, ToolTip = by, ClipText = true, StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel } });
        }

        foreach (var action in actions)
        {
            column.AddChild(action);
        }

        return new PanelContainer { StyleClasses = { StyleWolfgate.StyleClassCreatorCard }, Children = { column } };
    }
}
