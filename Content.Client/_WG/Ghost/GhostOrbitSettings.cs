using Content.Shared._WG.Ghost;
using Content.Shared._WG.GhostEvents;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._WG.Ghost;

/// <summary>
/// The ghost menu's settings behind its gear. Those that are plain choices are in Options > Wolfgate > Interface as well; here
/// each takes effect at once.
/// </summary>
public sealed class GhostOrbitSettings : PanelContainer
{
    /// <summary>The choices of a setting in order, by the name each has in the locale file.</summary>
    public static readonly string[] AfterWarpNames = { "stay-open", "fold-up", "separate-bar" };
    public static readonly string[] PlanetNames = { "buttons", "lines" };
    public static readonly string[] NextNames = { "this-group", "most-watched", "everyone-alive" };

    private const float TallestPanel = 320;

    private readonly GhostOrbitLook _look;
    private readonly IConfigurationManager _cfg;
    private readonly Dictionary<GhostOrbitColumn, Button> _columns = new();
    private readonly Dictionary<WGLiveEventKind, Button> _kinds = new();
    private readonly List<(Label Value, Func<string> Read)> _steps = new();

    /// <summary>Whether it was made for an admin, who has more columns to pick from.</summary>
    public readonly bool Staff;

    /// <summary>The choice of what happens after a warp.</summary>
    public readonly OptionButton AfterWarp;

    /// <summary>The choice of what Next and Previous go through.</summary>
    public readonly OptionButton Next;

    /// <summary>The choice of how planets stand in the Places tab.</summary>
    public readonly OptionButton Planets;

    /// <param name="hides">The list of whom the player hid, if there is one to show.</param>
    public GhostOrbitSettings(GhostOrbitLook look, IConfigurationManager cfg, Action resetPlace, bool staff = false, Control? hides = null)
    {
        _look = look;
        _cfg = cfg;
        Staff = staff;
        PanelOverride = look.Glass;
        var scroll = new ScrollContainer { HScrollEnabled = false, ReturnMeasure = true, MaxHeight = TallestPanel, HorizontalExpand = true };
        AddChild(scroll);
        var column = GhostOrbitLook.Down(6);
        column.HorizontalExpand = true;
        scroll.AddChild(column);

        Step(column, "wg-ghost-menu-text-size", () => Loc.GetString("wg-ghost-orbit-percent", ("percent", (int) MathF.Round(cfg.GetCVar(WGGhostMenuCVars.TextScale) * 100))),
            by => cfg.SetCVar(WGGhostMenuCVars.TextScale,
                Math.Clamp(MathF.Round(cfg.GetCVar(WGGhostMenuCVars.TextScale) * 10f + by) / 10f, GhostOrbitLook.MinTextScale, GhostOrbitLook.MaxTextScale)));
        Step(column, "wg-ghost-menu-icon-size", WGGhostMenuCVars.IconSize, 4, GhostOrbitLook.MinIcon, GhostOrbitLook.MaxIcon);
        Step(column, "wg-ghost-menu-spacing", WGGhostMenuCVars.Spacing, 1, 0, GhostOrbitLook.MaxSpacing);
        Step(column, "wg-ghost-menu-list-columns", WGGhostMenuCVars.ListColumns, 1, 1, GhostOrbitLook.MaxColumns);
        Note(column, "wg-ghost-menu-list-columns-note");

        AfterWarp = Choice(column, WGGhostMenuCVars.AfterWarp, "wg-ghost-menu-after-warp", AfterWarpNames);
        Next = Choice(column, WGGhostMenuCVars.Next, "wg-ghost-menu-next", NextNames);
        Planets = Choice(column, WGGhostMenuCVars.Planets, "wg-ghost-menu-planets", PlanetNames);

        Caption(column, "wg-ghost-menu-watch-kinds");
        Note(column, "wg-ghost-menu-watch-kinds-note");
        var kinds = GhostOrbitLook.Wrap();
        column.AddChild(kinds);
        foreach (var kind in Enum.GetValues<WGLiveEventKind>())
        {
            var key = look.Key(Loc.GetString($"wg-ghost-menu-watch-kind-{kind.ToString().ToLowerInvariant()}"), () => Toggle(kind),
                Loc.GetString($"wg-ghost-menu-watch-kind-{kind.ToString().ToLowerInvariant()}-tooltip"), toggle: true);
            _kinds[kind] = key;
            kinds.AddChild(key);
        }

        Caption(column, "wg-ghost-menu-table-columns");
        Note(column, "wg-ghost-menu-table-columns-note");
        var columns = GhostOrbitLook.Wrap();
        column.AddChild(columns);
        foreach (var (known, _, forStaff, _) in GhostOrbitTableColumns.All)
        {
            if (known == GhostOrbitColumn.Character || forStaff && !staff)
                continue;

            var key = look.Key(GhostOrbitTableColumns.Name(known), () => Toggle(known),
                Loc.GetString("wg-ghost-menu-table-column-tooltip", ("column", GhostOrbitTableColumns.Name(known))), toggle: true);
            _columns[known] = key;
            columns.AddChild(key);
        }

        column.AddChild(look.Key(Loc.GetString("wg-ghost-menu-table-reset"), () => Save(WGGhostMenuCVars.TableColumns, string.Empty)));
        if (hides != null)
            column.AddChild(hides);
        column.AddChild(look.Key(Loc.GetString("wg-ghost-menu-reset-place"), resetPlace));
    }

    /// <summary>Shows the settings as they are, also when the options change them.</summary>
    protected override void EnteredTree()
    {
        base.EnteredTree();
        _cfg.OnValueChanged(WGGhostMenuCVars.AfterWarp, OnAfterWarp, true);
        _cfg.OnValueChanged(WGGhostMenuCVars.Next, OnNext, true);
        _cfg.OnValueChanged(WGGhostMenuCVars.Planets, OnPlanets, true);
        _cfg.OnValueChanged(WGGhostMenuCVars.TableColumns, OnTableColumns, true);
        _cfg.OnValueChanged(WGGhostWatchCVars.Categories, OnKinds, true);
        _cfg.OnValueChanged(WGGhostMenuCVars.TextScale, OnTextScale);
        _cfg.OnValueChanged(WGGhostMenuCVars.IconSize, OnSize);
        _cfg.OnValueChanged(WGGhostMenuCVars.Spacing, OnSize);
        _cfg.OnValueChanged(WGGhostMenuCVars.ListColumns, OnSize);
        ShowSteps();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _cfg.UnsubValueChanged(WGGhostMenuCVars.AfterWarp, OnAfterWarp);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.Next, OnNext);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.Planets, OnPlanets);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.TableColumns, OnTableColumns);
        _cfg.UnsubValueChanged(WGGhostWatchCVars.Categories, OnKinds);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.TextScale, OnTextScale);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.IconSize, OnSize);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.Spacing, OnSize);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.ListColumns, OnSize);
    }

    private void OnAfterWarp(int value) => AfterWarp.TrySelectId(value);

    private void OnNext(int value) => Next.TrySelectId(value);

    private void OnPlanets(int value) => Planets.TrySelectId(value);

    private void OnTextScale(float value) => ShowSteps();

    private void OnSize(int value) => ShowSteps();

    private void ShowSteps()
    {
        foreach (var (value, read) in _steps)
        {
            GhostOrbitLook.Set(value, read());
        }
    }

    private void OnTableColumns(string setting)
    {
        var shown = GhostOrbitTableColumns.Parse(setting);
        foreach (var (column, key) in _columns)
        {
            key.Pressed = shown.Contains(column);
        }
    }

    private void OnKinds(int mask)
    {
        foreach (var (kind, key) in _kinds)
        {
            key.Pressed = (mask & 1 << (int) kind) != 0;
        }
    }

    private void Toggle(GhostOrbitColumn column)
    {
        var shown = GhostOrbitTableColumns.Parse(_cfg.GetCVar(WGGhostMenuCVars.TableColumns));
        GhostOrbitTableColumns.Toggle(shown, column);
        Save(WGGhostMenuCVars.TableColumns, GhostOrbitTableColumns.Write(shown));
    }

    private void Toggle(WGLiveEventKind kind)
    {
        Save(WGGhostWatchCVars.Categories, _cfg.GetCVar(WGGhostWatchCVars.Categories) ^ 1 << (int) kind);
    }

    private void Save<T>(CVarDef<T> setting, T value) where T : notnull
    {
        _cfg.SetCVar(setting, value);
        _cfg.SaveToFile();
    }

    private void Caption(BoxContainer column, string name)
    {
        var caption = _look.Text(_look.Skin.Text);
        caption.Text = Loc.GetString(name);
        column.AddChild(caption);
    }

    /// <summary>A line that explains a setting, broken where the panel ends.</summary>
    private void Note(BoxContainer column, string name)
    {
        var note = new RichTextLabel { HorizontalExpand = true };
        note.SetMessage(Loc.GetString(name), _look.Skin.TextMuted);
        column.AddChild(note);
    }

    private void Step(BoxContainer column, string name, CVarDef<int> setting, int step, int least, int most)
    {
        Step(column, name, () => _cfg.GetCVar(setting).ToString(), by => _cfg.SetCVar(setting, Math.Clamp(_cfg.GetCVar(setting) + by * step, least, most)));
    }

    /// <summary>A setting with a key for less and one for more.</summary>
    private void Step(BoxContainer column, string name, Func<string> read, Action<int> change)
    {
        var line = GhostOrbitLook.Across();
        column.AddChild(line);
        var caption = _look.Fitted(_look.Skin.Text);
        caption.Text = Loc.GetString(name);
        line.AddChild(caption);

        var value = _look.Text(_look.Skin.Text, _look.Mono);
        value.MinWidth = 44;
        value.Align = Label.AlignMode.Center;
        line.AddChild(_look.IconKey("minus", Loc.GetString("wg-ghost-menu-less"), () => Change(-1)));
        line.AddChild(value);
        line.AddChild(_look.IconKey("plus", Loc.GetString("wg-ghost-menu-more"), () => Change(1)));
        _steps.Add((value, read));

        void Change(int by)
        {
            change(by);
            _cfg.SaveToFile();
        }
    }

    private OptionButton Choice(BoxContainer column, CVarDef<int> setting, string name, string[] choices)
    {
        Caption(column, name);
        var button = new OptionButton { HorizontalExpand = true };
        for (var i = 0; i < choices.Length; i++)
        {
            button.AddItem(Loc.GetString($"{name}-{choices[i]}"), i);
        }

        button.OnItemSelected += args =>
        {
            button.SelectId(args.Id);
            Save(setting, args.Id);
        };
        column.AddChild(button);
        return button;
    }
}
