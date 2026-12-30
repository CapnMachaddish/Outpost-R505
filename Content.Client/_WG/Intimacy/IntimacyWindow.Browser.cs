using System.Linq;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Intimacy;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Intimacy;

internal sealed partial class IntimacyWindow
{
    private enum Page : byte { Actions, Favorites, Recent, Anatomy, Boundaries, Care }
    private enum Region : byte { All, Body, Face, Chest, Groin, Rear, Ears, Tail, Wings, Horns, Antennae, Fur, Scales, Feathers, Fins, Mandibles, Slime, Synthetic, Feet }

    private readonly BoxContainer _tabs = Row(4);
    private readonly BoxContainer _filters = Row(6);
    private readonly LineEdit _search = new() { Name = "ActionSearch", HorizontalExpand = true };
    private readonly OptionButton _region = new() { Name = "TargetRegion", MinWidth = 128 };
    private readonly OptionButton _group = new() { Name = "ActionGroup", MinWidth = 156 };
    private readonly Label _matches = new() { Name = "MatchCount", Modulate = Mint, VerticalAlignment = VAlignment.Center };
    private readonly Button _reset = new() { Name = "ResetFilters", Text = Loc.GetString("wg-intimacy-reset") };
    private readonly Dictionary<Page, ContainerButton> _pages = new();
    private readonly HashSet<string> _favorites = new();
    private readonly List<string> _recent = new();
    private Page _page;
    private string? _singleMatch;
    private string? _queued;

    /// <summary>The buttons of each action, in the list and among the suggestions.</summary>
    private readonly Dictionary<string, ContainerButton> _listed = new();
    private readonly Dictionary<string, ContainerButton> _suggested = new();

    /// <summary>How far an action done once is, on its buttons.</summary>
    private readonly List<ProgressBar> _running = new();

    /// <summary>The browser survives meter updates. Only the recent history expires when the panel closes.</summary>
    private void BuildBrowser()
    {
        Tab(Page.Actions, "layer-group");
        Tab(Page.Favorites, "star");
        Tab(Page.Recent, "clock");
        Tab(Page.Anatomy, "heart-pulse");
        Tab(Page.Boundaries, "shield-halved");
        Tab(Page.Care, "user");
        _search.PlaceHolder = Loc.GetString("wg-intimacy-search");
        _search.OnTextChanged += _ => Browse(true);
        _search.OnTextEntered += _ =>
        {
            if (_singleMatch == null || !_filters.Visible)
                return;
            Start(_singleMatch);
        };
        _filters.AddChild(Icon("magnifying-glass", Muted));
        _filters.AddChild(_search);
        _filters.AddChild(_matches);
        _group.AddItem(Loc.GetString("wg-intimacy-all-groups"), 0);
        foreach (var group in Enum.GetValues<IntimacyGroup>().OrderBy(g => g.Rank()))
            _group.AddItem(GroupName(group), (int) group + 1);
        foreach (var region in Enum.GetValues<Region>())
            _region.AddItem(RegionName(region), (int) region);
        foreach (var filter in new[] { _group, _region })
        {
            filter.SelectId(0);
            filter.OnItemSelected += args =>
            {
                filter.SelectId(args.Id);
                Browse(true);
            };
            _filters.AddChild(filter);
        }
        _reset.OnPressed += _ =>
        {
            ClearFilters();
            Browse(true);
        };
        _filters.AddChild(_reset);
    }

    private void ClearFilters()
    {
        _search.SetText(string.Empty);
        _region.SelectId(0);
        _group.SelectId(0);
    }

    private void Tab(Page page, string icon)
    {
        var tab = Key($"Tab{page}", icon, Loc.GetString($"wg-intimacy-page-{page}"));
        tab.OnPressed += _ =>
        {
            if (page != _page)
            {
                ClearFilters();
                _page = page;
            }
            Browse(true);
        };
        _pages.Add(page, tab);
        _tabs.AddChild(tab);
    }

    private static ContainerButton Key(string name, string icon, string title, Color? color = null)
    {
        var button = new ContainerButton
        {
            Name = name,
            HorizontalExpand = true,
            MinHeight = 32,
            StyleClasses = { ContainerButton.StyleClassButton },
            ToolTip = title,
        };
        var row = Row(6);
        row.AddChild(Icon(icon, color ?? Muted));
        row.AddChild(new Label
        {
            Text = title, ClipText = true, HorizontalExpand = true, VerticalAlignment = VAlignment.Center,
        });
        button.AddChild(row);
        return button;
    }

    private static string GroupName(IntimacyGroup group) => Loc.GetString($"wg-intimacy-group-{group}");
    private static string RegionName(Region region) => Loc.GetString($"wg-intimacy-region-{region}");

    private static string GroupIcon(IntimacyGroup group) => group switch
    {
        IntimacyGroup.Friendly => "handshake",
        IntimacyGroup.Affection => "heart",
        IntimacyGroup.Touch => "hand",
        IntimacyGroup.Intimate => "hand-holding-heart",
        IntimacyGroup.Aftercare => "mug-hot",
        _ => "circle-dot",
    };

    private static Region TargetRegion(IntimacyActionPrototype action) => action.Target switch
    {
        ContactSite.Mouth => Region.Face,
        ContactSite.Chest => Region.Chest,
        ContactSite.Penis or ContactSite.Vagina or ContactSite.Groin => Region.Groin,
        ContactSite.Rear => Region.Rear,
        ContactSite.Ears => Region.Ears,
        ContactSite.Tail => Region.Tail,
        ContactSite.Wings => Region.Wings,
        ContactSite.Horns => Region.Horns,
        ContactSite.Antennae => Region.Antennae,
        ContactSite.Fur => Region.Fur,
        ContactSite.Scales => Region.Scales,
        ContactSite.Feathers => Region.Feathers,
        ContactSite.Fins => Region.Fins,
        ContactSite.Mandibles => Region.Mandibles,
        ContactSite.Slime => Region.Slime,
        ContactSite.Synthetic => Region.Synthetic,
        ContactSite.Feet or ContactSite.Paws => Region.Feet,
        _ => Region.Body,
    };

    private void Remember(string id)
    {
        _recent.Remove(id);
        _recent.Insert(0, id);
        if (_recent.Count > 6)
            _recent.RemoveAt(6);
    }

    /// <summary>Filter only server-offered actions. Never keep a selection after access is lost.</summary>
    private void Browse(bool resetScroll = false)
    {
        if (_view is not { } view || !Listed(view) && !_changing)
            return;

        if (resetScroll)
            _scroll.SetScrollValue(Vector2.Zero);
        _body.RemoveAllChildren();
        _listed.Clear();
        _tabs.Visible = true;
        _filters.Visible = _page is Page.Actions or Page.Favorites or Page.Recent;
        _pages[Page.Boundaries].Visible = !_changing;
        _pages[Page.Care].Visible = !_changing;
        foreach (var (page, button) in _pages)
            button.StyleBoxOverride = page == _page ? Highlight() : null;

        if (_changing)
            Note(view.Paused ? view.MyPause ? "wg-intimacy-my-pause" : "wg-intimacy-other-pause" : "wg-intimacy-changing");
        if (_page == Page.Anatomy)
        {
            Anatomy();
            return;
        }
        if (_page == Page.Boundaries)
        {
            Boundaries(view);
            return;
        }
        if (_page == Page.Care)
        {
            Care(view);
            return;
        }

        var words = _search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        _reset.Disabled = _search.Text.Length == 0 && _region.SelectedId == 0 && _group.SelectedId == 0;
        var offered = view.Choices ?? Array.Empty<string>();
        var actions = offered.Select(id => _proto.Index<IntimacyActionPrototype>(id));
        if (_page == Page.Favorites)
            actions = actions.Where(a => _favorites.Contains(a.ID));
        else if (_page == Page.Recent)
            actions = actions.Where(a => _recent.Contains(a.ID)).OrderBy(a => _recent.IndexOf(a.ID));
        var available = actions.ToArray();
        for (var i = 1; i < _region.ItemCount; i++)
            _region.SetItemDisabled(i, !available.Any(a => (int) TargetRegion(a) == _region.GetItemId(i)));
        for (var i = 1; i < _group.ItemCount; i++)
            _group.SetItemDisabled(i, !available.Any(a => (int) a.Group + 1 == _group.GetItemId(i)));
        var choices = available.Where(a => (_region.SelectedId == 0 || (int) TargetRegion(a) == _region.SelectedId)
            && (_group.SelectedId == 0 || (int) a.Group + 1 == _group.SelectedId)
            && Matches(a, words)).ToArray();
        _singleMatch = choices.Length == 1 ? choices[0].ID : null;
        _matches.Text = Loc.GetString("wg-intimacy-results", ("count", choices.Length), ("total", available.Length));
        if (choices.Length == 0 && view.WaitSeconds == 0 && !view.Paused)
        {
            Note(offered.Length == 0 ? "wg-intimacy-no-actions"
                : _page == Page.Favorites && _favorites.Count == 0 ? "wg-intimacy-no-favorites"
                : _page == Page.Recent && _recent.Count == 0 ? "wg-intimacy-no-recent"
                : available.Length == 0 ? "wg-intimacy-unavailable" : "wg-intimacy-no-match");
        }

        IntimacyGroup? previous = null;
        GridContainer? grid = null;
        foreach (var action in choices)
        {
            if (grid == null || _page != Page.Recent && action.Group != previous)
            {
                if (_page != Page.Recent)
                    _body.AddChild(new Label { Text = GroupName(action.Group), Modulate = Rose });
                previous = action.Group;
                grid = new GridContainer { Columns = 2, HorizontalExpand = true };
                _body.AddChild(grid);
            }
            grid.AddChild(Choice(action));
        }
        LockedEggs(view, offered, words);
        History();
        ShowRunning(view);
    }

    /// <summary>Puts a short bar on the buttons of an action done once, and takes it off as that ends.</summary>
    private void ShowRunning(IntimacyView view)
    {
        foreach (var bar in _running)
        {
            bar.Orphan();
        }

        _running.Clear();
        if (!view.Single || view.Action is not { } id)
            return;

        foreach (var buttons in new[] { _listed, _suggested })
        {
            if (!buttons.TryGetValue(id, out var button))
                continue;

            var bar = Meter(Mint, 3);
            bar.Name = "Running";
            bar.VerticalAlignment = VAlignment.Bottom;
            button.AddChild(bar);
            _running.Add(bar);
        }
    }

    private static bool Matches(IntimacyActionPrototype action, string[] words)
    {
        if (words.Length == 0)
            return true;
        var text = Loc.GetString(action.Name) + " " + RegionName(TargetRegion(action));
        if (action.Stance != PairPose.Free)
            text += " " + PoseLabel(action.Stance);
        return words.All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    private static StyleBoxFlat Highlight()
    {
        var box = new StyleBoxFlat
        {
            BackgroundColor = Color.FromHex("#493043"),
            BorderThickness = new Thickness(3, 0, 0, 0),
            BorderColor = Rose,
        };
        box.SetContentMarginOverride(StyleBox.Margin.All, 6);
        return box;
    }

    private BoxContainer Choice(IntimacyActionPrototype action)
    {
        var row = Row(2);
        row.HorizontalExpand = true;
        var choose = Key(action.ID, GroupIcon(action.Group), Loc.GetString(action.Name), Rose);
        choose.ToolTip = Details(action);
        choose.MinHeight = 34;
        if (_queued == action.ID)
            choose.StyleBoxOverride = Highlight();
        choose.OnPressed += _ => Start(action.ID);
        _listed[action.ID] = choose;
        row.AddChild(choose);

        var starred = _favorites.Contains(action.ID);
        var star = new ContainerButton
        {
            Name = $"Star{action.ID}",
            MinWidth = 32,
            ToolTip = Loc.GetString(starred ? "wg-intimacy-unstar" : "wg-intimacy-star"),
            StyleClasses = { ContainerButton.StyleClassButton },
        };
        var glyph = WGFontAwesome.Label("star", 12, starred ? WGFontAwesomeStyle.Solid : WGFontAwesomeStyle.Regular);
        glyph.HorizontalAlignment = HAlignment.Center;
        glyph.VerticalAlignment = VAlignment.Center;
        glyph.Modulate = starred ? Color.FromHex("#FFD482") : Muted;
        star.AddChild(glyph);
        star.OnPressed += _ =>
        {
            if (!_favorites.Add(action.ID))
                _favorites.Remove(action.ID);
            _config.SetCVar(InteractionPreferences.Favorites, string.Join(",", _favorites.OrderBy(id => id)));
            _config.SaveToFile();
            Browse();
            Suggest(_view!);
        };
        row.AddChild(star);
        return row;
    }

    /// <summary>What the action does for this player at the chosen pace and intensity.</summary>
    private string Effects(IntimacyActionPrototype action, bool receiving = false)
    {
        var lead = !receiving && _view?.Solo == false;
        var gain = action.GainAt(_intensity, lead);
        var limit = _view?.Solo == true ? action.SoloPleasureLimit : action.PleasureLimit(!receiving);
        var text = gain == 0 ? Loc.GetString("wg-intimacy-neutral")
            : Loc.GetString(limit switch { 0 => "wg-intimacy-effect", 100 => "wg-intimacy-effect-pleasure", _ => "wg-intimacy-effect-tease" },
                ("limit", limit),
                ("amount", (gain * (_view?.ArousalSensitivity ?? 100) / 100f).ToString("0.##")),
                ("pleasure", (gain * (_view?.Sensitivity ?? 100) / 100f).ToString("0.##")),
                ("seconds", (action.Interval(_pace) / 1000f).ToString("0.##")));
        var cost = action.Cost(_intensity, receiving);
        if (cost > 0)
            text += "\n" + Loc.GetString("wg-intimacy-effort", ("cost", cost.ToString("0.##")));
        var airloss = action.AirlossAt(_intensity);
        if (airloss > 0)
            text += "\n" + Loc.GetString(receiving != action.Reverse ? "wg-intimacy-airloss-self" : "wg-intimacy-airloss-partner",
                ("amount", airloss.ToString("0.##")));
        return text;
    }

    private string Details(IntimacyActionPrototype action)
    {
        var area = Loc.GetString("wg-intimacy-target", ("group", GroupName(action.Group)), ("area", RegionName(TargetRegion(action))));
        if (action.Stance != PairPose.Free)
            area += " / " + PoseLabel(action.Stance);
        return Loc.GetString(action.Name) + "\n" + ActionLine(_view!, action, _pace, _intensity) + "\n" + area
            + "\n" + Effects(action);
    }

    /// <summary>Start at once with the current rhythm, or once the short delay between starts or one done once is over.</summary>
    private void Start(string id)
    {
        if (_view is not { } view || view.Choices?.Contains(id) != true)
            return;
        if (_delay > 0 || view.Single)
        {
            _queued = id;
            if (_tabs.Visible)
                Browse();
            return;
        }

        _queued = null;
        var action = _proto.Index<IntimacyActionPrototype>(id);
        var mine = action.Source == ContactSite.Groin || view.Solo && action.Target == ContactSite.Groin;
        var partner = !view.Solo && action.Target == ContactSite.Groin;
        _send(new IntimacyRequest(Revision, IntimacyCommand.Start, id, pace: _pace, intensity: _intensity,
            focus: mine ? Focus(view, false) : GenitalSlotFlags.None,
            partnerFocus: partner ? Focus(view, true) : GenitalSlotFlags.None,
            once: !_config.GetCVar(InteractionPreferences.Repeat)));
    }

    private void Boundaries(IntimacyView view)
    {
        Note("wg-intimacy-boundary-hint");
        foreach (var group in Enum.GetValues<IntimacyGroup>().OrderBy(g => g.Rank()))
        {
            if (group == IntimacyGroup.Aftercare && !view.Continuity)
                continue;
            var allowed = new CheckBox
            {
                Name = $"Allow{group}",
                Text = GroupName(group),
                Pressed = !view.Blocked.Contains(group),
                MinHeight = 34,
            };
            allowed.OnToggled += _ =>
            {
                allowed.Disabled = true;
                var mask = _config.GetCVar(InteractionPreferences.BlockedGroups);
                var bit = 1 << (int) group;
                _config.SetCVar(InteractionPreferences.BlockedGroups, allowed.Pressed ? mask & ~bit : mask | bit);
                _config.SaveToFile();
            };
            _body.AddChild(allowed);
        }

        var tune = new CheckBox
        {
            Name = "PartnerTune",
            Text = Loc.GetString("wg-intimacy-partner-tune"),
            ToolTip = Loc.GetString("wg-intimacy-partner-tune-desc"),
            Pressed = _config.GetCVar(InteractionPreferences.PartnerTune),
            MinHeight = 34,
        };
        tune.OnToggled += args =>
        {
            _config.SetCVar(InteractionPreferences.PartnerTune, args.Pressed);
            _config.SaveToFile();
        };
        _body.AddChild(tune);

        if (view.RoundBlocks.Length == 0)
            return;

        _body.AddChild(new Label { Text = Loc.GetString("wg-intimacy-blocked-heading"), StyleClasses = { "LabelKeyText" } });
        foreach (var block in view.RoundBlocks)
        {
            var row = Row(6);
            row.AddChild(new Label
            {
                Text = block.Name, ClipText = true, HorizontalExpand = true, VerticalAlignment = VAlignment.Center,
            });
            var unblock = new Button
            {
                Name = $"Unblock{block.Id}",
                Text = Loc.GetString("wg-intimacy-unblock"),
                ToolTip = Loc.GetString("wg-intimacy-unblock-hint"),
                MinHeight = 34,
            };
            unblock.OnPressed += _ =>
            {
                unblock.Disabled = true;
                _send(new IntimacyRequest(Revision, IntimacyCommand.Unblock, block: block.Id));
            };
            row.AddChild(unblock);
            _body.AddChild(row);
        }
    }

    private void Care(IntimacyView view)
    {
        var effects = new CheckBox
        {
            Name = "PleasureEffects",
            Text = Loc.GetString("wg-intimacy-screen-effects"),
            ToolTip = Loc.GetString("wg-intimacy-screen-effects-hint"),
            Pressed = _config.GetCVar(InteractionPreferences.ScreenEffects),
        };
        effects.OnToggled += _ =>
        {
            _config.SetCVar(InteractionPreferences.ScreenEffects, effects.Pressed);
            _config.SaveToFile();
        };
        _body.AddChild(effects);
        Equipment(view);
        if (!view.Equipment && !view.CanWipe && !view.CanReleaseFluid && view.PregnancyStage == 0)
            Note("wg-intimacy-no-care");
        if (view.CanReleaseFluid)
            Warn("wg-intimacy-drain", "wg-intimacy-drain-warning", IntimacyCommand.ReleaseFluid);
        if (view.CanWipe)
            Warn("wg-intimacy-wipe", "wg-intimacy-wipe-warning", IntimacyCommand.Wipe);
        if (view.PregnancyStage > 0 && !view.Solo)
            Note("wg-intimacy-solo-care");
        else if (view.EggsRemaining > 0)
            Warn("wg-intimacy-egg-clear", "wg-intimacy-egg-clear-warning", IntimacyCommand.ClearPregnancy);
        else if (view.PregnancyStage > 0)
            Warn("wg-intimacy-clear", "wg-intimacy-clear-warning", IntimacyCommand.ClearPregnancy);
    }
}
