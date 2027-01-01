using System.Numerics;
using Content.Client._WG.Guidebook.Settings;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Guidebook;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>
/// The guidebook's own settings, opened from its toolbar. Every change is saved at once; the same settings sit on the
/// Wolfgate Interface tab of the options.
/// </summary>
public sealed partial class WGGuideSettingsWindow : FancyWindow
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private readonly CheckBox _hoverPreviews;
    private readonly CheckBox _autoLinks;
    private readonly OptionButton _textScale;
    private readonly OptionButton _startPage;
    private readonly OptionButton _treeDepth;
    private readonly CheckBox _autoOpen;
    private readonly BoxContainer _sections;
    private readonly Label _noSections;

    public WGGuideSettingsWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("wg-guidebook-settings-title");
        SetSize = new Vector2(540, 640);
        MinSize = new Vector2(320, 300);
        Resizable = true;

        _hoverPreviews = new CheckBox { Text = Loc.GetString("wg-guidebook-settings-hover-previews") };
        _hoverPreviews.OnToggled += args => Set(WGGuidebookSettingsCVars.HoverPreviews, args.Pressed);

        _autoLinks = new CheckBox { Text = Loc.GetString("wg-guidebook-settings-auto-links") };
        _autoLinks.OnToggled += args => Set(WGGuidebookSettingsCVars.AutoLinks, args.Pressed);

        _textScale = new OptionButton { HorizontalExpand = true };
        for (var i = 0; i < WGGuideSettings.TextScaleSteps.Length; i++)
        {
            _textScale.AddItem(Loc.GetString("wg-guidebook-settings-text-size-value",
                ("percent", (int) MathF.Round(WGGuideSettings.TextScaleSteps[i] * 100))), i);
        }

        _textScale.OnItemSelected += args =>
        {
            _textScale.SelectId(args.Id);
            Set(WGGuidebookSettingsCVars.TextScale, WGGuideSettings.TextScaleSteps[args.Id]);
        };

        _startPage = new OptionButton { HorizontalExpand = true };
        for (var i = 0; i < WGGuideSettings.StartPages.Length; i++)
        {
            _startPage.AddItem(Loc.GetString($"wg-guidebook-settings-start-{WGGuideSettings.StartPages[i]}"), i);
        }

        _startPage.OnItemSelected += args =>
        {
            _startPage.SelectId(args.Id);
            Set(WGGuidebookSettingsCVars.StartPage, WGGuideSettings.StartPages[args.Id]);
        };

        _treeDepth = new OptionButton { HorizontalExpand = true };
        for (var depth = 0; depth <= WGGuidebookSettingsCVars.MaxTreeDepth; depth++)
        {
            _treeDepth.AddItem(Loc.GetString("wg-guidebook-settings-tree-depth-value", ("depth", depth)), depth);
        }

        _treeDepth.OnItemSelected += args =>
        {
            _treeDepth.SelectId(args.Id);
            Set(WGGuidebookSettingsCVars.TreeDepth, args.Id);
        };

        _autoOpen = new CheckBox { Text = Loc.GetString("wg-guidebook-settings-auto-open") };
        _autoOpen.OnToggled += args => Set(WGGuidebookSettingsCVars.AutoOpenNewPlayers, args.Pressed);

        _sections = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(8, 0, 0, 0) };
        _noSections = new Label { Text = Loc.GetString("wg-guidebook-settings-sections-none"), FontColorOverride = Color.DarkGray };

        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(8),
            SeparationOverride = 4,
        };
        body.AddChild(_hoverPreviews);
        body.AddChild(_autoLinks);
        body.AddChild(Row("wg-guidebook-settings-text-size", _textScale));
        body.AddChild(Row("wg-guidebook-settings-start-page", _startPage));
        body.AddChild(Row("wg-guidebook-settings-tree-depth", _treeDepth));
        body.AddChild(_autoOpen);
        body.AddChild(new Label
        {
            Text = Loc.GetString("wg-guidebook-settings-sections"),
            StyleClasses = { "LabelKeyText" },
            Margin = new Thickness(0, 6, 0, 0),
        });
        body.AddChild(new Label { Text = Loc.GetString("wg-guidebook-settings-sections-hint"), FontColorOverride = Color.DarkGray });
        body.AddChild(_noSections);
        body.AddChild(_sections);

        var scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true };
        scroll.AddChild(body);
        ContentsContainer.AddChild(scroll);
    }

    /// <summary>Shows the current values and one checkbox per top-level section, ticked when the section is shown.</summary>
    public void Refresh(IReadOnlyList<ProtoId<GuideEntryPrototype>> sections)
    {
        _hoverPreviews.Pressed = _cfg.GetCVar(WGGuidebookSettingsCVars.HoverPreviews);
        _autoLinks.Pressed = _cfg.GetCVar(WGGuidebookSettingsCVars.AutoLinks);
        _textScale.SelectId(NearestStep(_cfg.GetCVar(WGGuidebookSettingsCVars.TextScale)));
        var start = Array.IndexOf(WGGuideSettings.StartPages, _cfg.GetCVar(WGGuidebookSettingsCVars.StartPage));
        _startPage.SelectId(Math.Max(start, 0));
        _treeDepth.SelectId(Math.Clamp(_cfg.GetCVar(WGGuidebookSettingsCVars.TreeDepth), 0, WGGuidebookSettingsCVars.MaxTreeDepth));
        _autoOpen.Pressed = _cfg.GetCVar(WGGuidebookSettingsCVars.AutoOpenNewPlayers);

        _sections.RemoveAllChildren();
        var ids = new List<string>();
        foreach (var section in sections)
        {
            ids.Add(section.Id);
        }

        var hidden = WGGuideSettings.ParseHidden(_cfg.GetCVar(WGGuidebookSettingsCVars.HiddenSections), ids);
        foreach (var id in ids)
        {
            var name = _proto.TryIndex<GuideEntryPrototype>(id, out var entry) ? Loc.GetString(entry.Name) : id;
            var box = new CheckBox { Text = name, Pressed = !hidden.Contains(id) };
            box.OnToggled += args => SetSectionShown(id, args.Pressed);
            _sections.AddChild(box);
        }

        _noSections.Visible = ids.Count == 0;
    }

    private void SetSectionShown(string id, bool shown)
    {
        var hidden = WGGuideSettings.ParseList(_cfg.GetCVar(WGGuidebookSettingsCVars.HiddenSections));
        hidden.Remove(id);
        if (!shown)
            hidden.Add(id);

        Set(WGGuidebookSettingsCVars.HiddenSections, WGGuideSettings.FormatList(hidden));
    }

    private void Set<T>(CVarDef<T> cvar, T value) where T : notnull
    {
        _cfg.SetCVar(cvar, value);
        _cfg.SaveToFile();
    }

    private static int NearestStep(float scale)
    {
        var best = 0;
        for (var i = 1; i < WGGuideSettings.TextScaleSteps.Length; i++)
        {
            if (MathF.Abs(WGGuideSettings.TextScaleSteps[i] - scale) < MathF.Abs(WGGuideSettings.TextScaleSteps[best] - scale))
                best = i;
        }

        return best;
    }

    private static BoxContainer Row(string label, Control control)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true };
        row.AddChild(new Label { Text = Loc.GetString(label), MinWidth = 140, VerticalAlignment = VAlignment.Center });
        row.AddChild(control);
        return row;
    }
}
