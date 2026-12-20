using System.Linq;
using System.Numerics;
using Content.Client._WG.Guidebook.Settings;
using Content.Client._WG.LoreBook;
using Content.Client.Stylesheets;
using Content.Shared._WG.Guidebook;
using Content.Shared.Guidebook;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    private IConfigurationManager _settingsCfg => _cfg;
    [Dependency] private IResourceCache _settingsResCache = default!;

    private readonly HashSet<string> _settingsHidden = new();
    private readonly List<ProtoId<GuideEntryPrototype>> _settingsSections = new();
    private Func<GuideEntry, bool> _settingsBaseVisibility = default!;
    private WGGuideSettingsWindow? _settingsWindow;
    private Vector2 _settingsRestoredSize;
    private Stylesheet? _settingsBaseSheet;
    private int _settingsTextSize;

    /// <summary>
    /// True while the window lists the whole book rather than one feature's pages; the controller sets it before each
    /// <see cref="UpdateGuides"/>. Only then do hidden sections apply and an open with no page asked for show home.
    /// </summary>
    public bool WholeBook { get; set; }

    /// <summary>The whole book's top-level sections from its last build, hidden ones included, in display order.</summary>
    public IReadOnlyList<ProtoId<GuideEntryPrototype>> SectionRoots => _settingsSections;

    /// <summary>Raised when <see cref="SectionRoots"/> changes.</summary>
    public event Action? SectionRootsChanged;

    /// <summary>The settings button in the toolbar.</summary>
    public Button SettingsButton { get; private set; } = default!;

    partial void InitSettings()
    {
        var previous = TreeBuilder.Visibility;
        _settingsBaseVisibility = previous ?? new Func<GuideEntry, bool>(TreeBuilder.StockVisible);
        TreeBuilder.Visibility = SettingsVisible;
        SetHiddenSections(_settingsCfg.GetCVar(WGGuidebookSettingsCVars.HiddenSections));

        var recent = WGGuideSettings.ParseList(_settingsCfg.GetCVar(WGGuidebookSettingsCVars.Recent));
        SetRecent(recent.Select(id => new ProtoId<GuideEntryPrototype>(id)));

        RestoreSize();
        ApplyTextScale();

        TreeRebuilt += OnSettingsTreeRebuilt;
        PageShown += OnSettingsPageShown;
        RecentChanged += OnSettingsRecentChanged;
        WindowOpened += ApplyTextScale;
        WindowClosed += SaveSettingsState;

        SettingsButton = new Button();
        SetToolbarIcon(SettingsButton, "gear", "wg-guidebook-settings-button", "wg-guidebook-settings-button-tooltip");
        SettingsButton.OnPressed += _ => OpenSettings();
        ToolbarExtras.AddChild(SettingsButton);
    }

    /// <summary>Opens the settings window, or brings it to the front.</summary>
    public void OpenSettings()
    {
        if (_settingsWindow == null)
        {
            _settingsWindow = new WGGuideSettingsWindow();
            _settingsWindow.OnClose += () => _settingsWindow = null;
            _settingsWindow.Refresh(SettingsSections());
            _settingsWindow.OpenCentered();
            return;
        }

        _settingsWindow.Refresh(SettingsSections());
        _settingsWindow.MoveToFront();
    }

    /// <summary>Takes the hidden sections setting's value; call <see cref="RebuildTree"/> after for it to show.</summary>
    public void SetHiddenSections(string value)
    {
        _settingsHidden.Clear();
        foreach (var id in WGGuideSettings.ParseList(value))
        {
            _settingsHidden.Add(id);
        }
    }

    /// <summary>Sets the page text size from the text scale setting, and again after the UI theme changed.</summary>
    public void ApplyTextScale()
    {
        var size = WGGuideSettings.TextSize(_settingsCfg.GetCVar(WGGuidebookSettingsCVars.TextScale));
        var sheet = UserInterfaceManager.Stylesheet;
        if (size == _settingsTextSize && sheet == _settingsBaseSheet)
            return;

        _settingsTextSize = size;
        _settingsBaseSheet = sheet;
        if (sheet == null || size == WGGuideSettings.BaseTextSize)
        {
            PageBody.Stylesheet = null;
            return;
        }

        // Type-only rules: they beat the theme's own type-only text rules by coming last, and lose to heading classes.
        var font = _settingsResCache.NotoStack(size: size);
        var rules = sheet.Rules.ToList();
        rules.Add(new StyleRule(new SelectorElement(typeof(RichTextLabel), null, null, null),
            new[] { new StyleProperty(Label.StylePropertyFont, font) }));
        rules.Add(new StyleRule(new SelectorElement(typeof(Label), null, null, null),
            new[] { new StyleProperty(Label.StylePropertyFont, font) }));
        PageBody.Stylesheet = new Stylesheet(rules);
    }

    /// <summary>Closes the settings window, saves the window size if the player changed it, and writes the settings file.</summary>
    public void SaveSettingsState()
    {
        _settingsWindow?.Close();

        var size = SetSize;
        if (!float.IsNaN(size.X) && !float.IsNaN(size.Y) && size != _settingsRestoredSize)
        {
            _settingsCfg.SetCVar(WGGuidebookSettingsCVars.WindowWidth, (int) MathF.Round(size.X));
            _settingsCfg.SetCVar(WGGuidebookSettingsCVars.WindowHeight, (int) MathF.Round(size.Y));
            _settingsRestoredSize = size;
        }

        _settingsCfg.SaveToFile();
    }

    private List<ProtoId<GuideEntryPrototype>> SettingsSections()
    {
        if (_settingsSections.Count > 0)
            return new List<ProtoId<GuideEntryPrototype>>(_settingsSections);

        return WGGuideSettings.StockSections(_proto, _entMan.System<WGLoreBookSystem>(), UserInterfaceManager);
    }

    private bool SettingsVisible(GuideEntry entry)
    {
        if (!_settingsBaseVisibility(entry))
            return false;

        if (!WholeBook || _settingsHidden.Count == 0 || !_settingsHidden.Contains(entry.Id))
            return true;

        return TreeBuilder.Shape is not { } shape || !shape.Roots.Contains(new ProtoId<GuideEntryPrototype>(entry.Id));
    }

    private void RestoreSize()
    {
        _settingsRestoredSize = SetSize;
        var width = _settingsCfg.GetCVar(WGGuidebookSettingsCVars.WindowWidth);
        var height = _settingsCfg.GetCVar(WGGuidebookSettingsCVars.WindowHeight);
        if (width <= 0 || height <= 0)
            return;

        SetSize = new Vector2(
            Math.Clamp(width, WGGuideSettings.MinWindowWidth, WGGuideSettings.MaxWindowSize),
            Math.Clamp(height, WGGuideSettings.MinWindowHeight, WGGuideSettings.MaxWindowSize));
        _settingsRestoredSize = SetSize;
    }

    private void OnSettingsTreeRebuilt()
    {
        // Depth 0 leaves only the top sections showing; each level more opens one more level of rows.
        var depth = Math.Clamp(_settingsCfg.GetCVar(WGGuidebookSettingsCVars.TreeDepth), 0, WGGuidebookSettingsCVars.MaxTreeDepth);
        if (depth > 0)
        {
            Tree.SetAllExpanded(true, depth - 1);
            if (Current is { } current && TreeBuilder.TryGetItem(current, out var item))
                Tree.ExpandParentEntries(item.Index);
        }

        if (!WholeBook || TreeBuilder.Shape is not { } shape)
            return;

        var roots = shape.Roots
            .Where(id => shape.Entries.TryGetValue(id, out var entry) && _settingsBaseVisibility(entry))
            .ToList();
        if (roots.SequenceEqual(_settingsSections))
            return;

        _settingsSections.Clear();
        _settingsSections.AddRange(roots);
        SectionRootsChanged?.Invoke();
    }

    private void OnSettingsPageShown(GuideEntry entry, WGGuidePage page, string? anchor)
    {
        if (_settingsCfg.GetCVar(WGGuidebookSettingsCVars.LastPage) != entry.Id)
            _settingsCfg.SetCVar(WGGuidebookSettingsCVars.LastPage, entry.Id);
    }

    private void OnSettingsRecentChanged()
    {
        var value = WGGuideSettings.FormatList(Recent.Select(id => id.Id));
        if (_settingsCfg.GetCVar(WGGuidebookSettingsCVars.Recent) != value)
            _settingsCfg.SetCVar(WGGuidebookSettingsCVars.Recent, value);
    }
}
