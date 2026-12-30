using System.Linq;
using Content.Client.Stylesheets;
using Content.Shared._WG.Intimacy;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Intimacy;

internal sealed partial class IntimacyWindow
{
    private const int SuggestionCount = 5;
    private const float TuneDelay = 1.05f;

    private readonly BoxContainer _scene = Column(6);
    private readonly Label _now = Heading();
    private readonly Label _wait = new() { Name = "WaitForPartner", Modulate = Rose };
    private readonly BoxContainer _rhythm = Row(14);
    private readonly Dictionary<InteractionPace, Button> _paces = new();
    private readonly Dictionary<InteractionIntensity, Button> _intensities = new();
    private readonly CheckBox _repeat = new() { Name = "Repeat", VerticalAlignment = VAlignment.Center };
    private readonly BoxContainer _postureRow = Row(8);
    private readonly Label _posture = new() { HorizontalExpand = true, ClipText = true, VerticalAlignment = VAlignment.Center };
    private readonly Label _holdStatus = new() { Name = "HoldStatus", Modulate = Mint, VerticalAlignment = VAlignment.Center };
    private readonly OptionButton _positions = new() { Name = "Position", MinWidth = 170 };
    private readonly Button _release = new() { Name = "ReleasePosition", Modulate = Rose };
    private readonly BoxContainer _focusRow = Row(8);
    private readonly GridContainer _next = new() { Columns = 3, HorizontalExpand = true };
    private readonly BoxContainer _finishRow = Row(6);
    private readonly PanelContainer _finishPlate;
    private readonly List<Func<IntimacyRequest>> _moves = new();
    private InteractionPace _pace;
    private InteractionIntensity _intensity;
    private string _positionKey = string.Empty;
    private string _nextKey = string.Empty;

    /// <summary>A key nothing has, so what it is of is made again.</summary>
    private const string Stale = "-";
    private bool _tuning;
    private float _tuneIn;

    private void BuildScene()
    {
        var title = Row(8);
        title.AddChild(_now);
        title.AddChild(_phase);
        _scene.AddChild(title);
        _scene.AddChild(_beat);
        _scene.AddChild(_wait);
        Segments(_paces, "Pace", "wg-intimacy-pace", value => _pace = value,
            InteractionPace.Slow, InteractionPace.Steady, InteractionPace.Quick);
        Segments(_intensities, "Intensity", "wg-intimacy-intensity", value => _intensity = value,
            InteractionIntensity.Gentle, InteractionIntensity.Normal, InteractionIntensity.Strong);
        _repeat.Text = Loc.GetString("wg-intimacy-repeat");
        _repeat.ToolTip = Loc.GetString("wg-intimacy-repeat-hint");
        _repeat.OnToggled += args =>
        {
            _config.SetCVar(InteractionPreferences.Repeat, args.Pressed);
            _config.SaveToFile();
            if (_view is { Phase: IntimacyPhase.Active })
                _send(new IntimacyRequest(Revision, IntimacyCommand.SetRepeat, once: !args.Pressed));
        };
        _rhythm.AddChild(_repeat);
        _scene.AddChild(_rhythm);

        _postureRow.AddChild(_posture);
        _postureRow.AddChild(_holdStatus);
        _postureRow.AddChild(_positions);
        _postureRow.AddChild(_release);
        _scene.AddChild(_postureRow);
        _positions.OnItemSelected += args =>
        {
            if (args.Id >= 0 && args.Id < _moves.Count)
                _send(_moves[args.Id]());
        };
        _release.OnPressed += _ => Release();
        BuildExtras();
        _scene.AddChild(_focusRow);
        _scene.AddChild(_next);
    }

    /// <summary>Three joined buttons. A press applies to the running action and to the next one.</summary>
    private void Segments<T>(Dictionary<T, Button> buttons, string name, string key, Action<T> pick, params T[] values)
        where T : struct, Enum
    {
        var row = Row(0);
        row.HorizontalExpand = true;
        for (var i = 0; i < values.Length; i++)
        {
            var value = values[i];
            var button = new Button
            {
                Name = $"{name}{value}",
                Text = Loc.GetString($"{key}-{value}"),
                ToolTip = Loc.GetString(key),
                ToggleMode = true,
                HorizontalExpand = true,
                StyleClasses = { i == 0 ? StyleBase.ButtonOpenRight : i == values.Length - 1 ? StyleBase.ButtonOpenLeft : StyleBase.ButtonOpenBoth },
            };
            button.OnPressed += _ =>
            {
                pick(value);
                ShowRhythm();
                if (_view is not { } view)
                    return;
                _tuning = view.Phase == IntimacyPhase.Active;
                if (_tabs.Visible)
                    Browse();
                Suggest(view);
            };
            buttons.Add(value, button);
            row.AddChild(button);
        }
        _rhythm.AddChild(row);
    }

    private void ShowRhythm()
    {
        foreach (var (value, button) in _paces)
            button.Pressed = value == _pace;
        foreach (var (value, button) in _intensities)
        {
            button.Pressed = value == _intensity;
            Tint(button, IntensityColor(value));
        }
    }

    /// <summary>Shared by the intensity buttons, the action line and chat.</summary>
    private static Color IntensityColor(InteractionIntensity intensity) => intensity switch
    {
        InteractionIntensity.Gentle => Color.FromHex("#B8ECF2"),
        InteractionIntensity.Strong => Color.FromHex("#A65EEA"),
        _ => Color.FromHex("#F7B6CC"),
    };

    /// <summary>The selected button is filled with its colour. The others keep it on the text over a dark shade.</summary>
    private static void Tint(Button button, Color color)
    {
        var fill = button.Pressed ? color : Color.InterpolateBetween(Color.FromHex("#241F2A"), color, 0.22f);
        var text = button.Pressed ? Color.FromHex("#1B1420") : Color.InterpolateBetween(color, Color.White, 0.25f);
        button.ModulateSelfOverride = button.Disabled ? fill.WithAlpha(0.45f) : fill;
        button.Label.FontColorOverride = button.Disabled ? text.WithAlpha(0.55f) : text;
    }

    /// <summary>The server accepts one change a second. Collect quick presses and send the last state.</summary>
    private void AdvanceTuning(float delta)
    {
        _tuneIn = Math.Max(0f, _tuneIn - delta);
        if (!_tuning || _tuneIn > 0f)
            return;

        _tuning = false;
        if (_view is not { Phase: IntimacyPhase.Active, Paused: false } view
            || view.Pace == _pace && view.Intensity == _intensity)
            return;
        _tuneIn = TuneDelay;
        _send(new IntimacyRequest(Revision, IntimacyCommand.Tune, pace: _pace, intensity: _intensity));
    }

    private void UpdateScene(IntimacyView view, bool newChoices)
    {
        var active = view.Phase == IntimacyPhase.Active;
        var action = view.Action is { } id ? _proto.Index<IntimacyActionPrototype>(id) : null;
        _now.Text = action != null ? Loc.GetString(action.Name) : Loc.GetString("wg-intimacy-ready");
        _phase.Modulate = view.Paused ? Muted : Rose;
        _phase.Text = view.Paused ? Loc.GetString("wg-intimacy-phase-paused")
            : view.Reactions && active ? Loc.GetString($"wg-intimacy-rhythm-{view.Motion.Stage}")
            : Loc.GetString($"wg-intimacy-phase-{view.Phase}");
        _beat.Visible = active && !view.Single && !view.Paused && action is { Tunable: true };
        _wait.Visible = view.WaitSeconds > 0 && view.Phase != IntimacyPhase.Attached;
        _wait.Text = Loc.GetString("wg-intimacy-wait", ("seconds", view.WaitSeconds));

        // Follow the partner's changes, except while an own change is on its way.
        if (!active)
            _tuning = false;
        else if (!_tuning && _tuneIn <= 0f && action is { Tunable: true })
        {
            _pace = view.Pace;
            _intensity = view.Intensity;
        }
        _rhythm.Visible = view.Phase != IntimacyPhase.Attached;
        var locked = active && view.TuneLocked;
        foreach (var button in _paces.Values.Concat(_intensities.Values))
            button.Disabled = view.Paused || locked || active && action is not { Tunable: true };
        foreach (var button in _paces.Values)
            button.ToolTip = Loc.GetString(locked ? "wg-intimacy-tune-locked" : "wg-intimacy-pace");
        foreach (var button in _intensities.Values)
            button.ToolTip = Loc.GetString(locked ? "wg-intimacy-tune-locked" : "wg-intimacy-intensity");
        ShowRhythm();

        // The running action's own, which the partner may have set, and this player's choice for the next one.
        var sustained = active && action is { Sustained: true };
        _repeat.Pressed = sustained ? !view.Once : _config.GetCVar(InteractionPreferences.Repeat);
        _repeat.Disabled = view.Paused;
        UpdatePosition(view);
        UpdateExtras(view);

        // The pickers and suggestions stay as they were for one done once.
        if (view.Single && _nextKey.Length > 0)
        {
            if (newChoices)
                _nextKey = Stale;
            return;
        }

        var key = string.Join('|', new object?[] { view.Phase, view.Action, view.Paused, view.Continuity, view.Stance,
            view.RecoverySeconds > 0, Mood(view), Options(view, false), Options(view, true) });
        if (key == _nextKey && !newChoices)
            return;
        _nextKey = key;
        _focusRow.RemoveAllChildren();
        if (view.Phase != IntimacyPhase.Attached && !view.Paused)
        {
            FocusPicker(view, false);
            FocusPicker(view, true);
        }
        _focusRow.Visible = _focusRow.ChildCount > 0;
        Suggest(view);
    }

    /// <summary>One menu for posture, stance, embrace, partner poses and sprite order.</summary>
    private void UpdatePosition(IntimacyView view)
    {
        _postureRow.Visible = view.Posture != null;
        if (view.Posture is not { } posture)
            return;

        var self = Loc.GetString($"wg-intimacy-posture-{posture}");
        var text = view.Solo ? self : Loc.GetString("wg-intimacy-positions",
            ("self", self), ("partner", Loc.GetString($"wg-intimacy-posture-{view.PartnerPosture}")));
        if (view.Posed)
            text += " · " + (view.Embrace && view.Stance != PairPose.Embrace
                ? Loc.GetString("wg-intimacy-held-position", ("pose", PoseLabel(view.Stance))) : PoseLabel(view.Stance));
        _posture.Text = _posture.ToolTip = text;

        var held = view.Hold != PartnerHold.None;
        _holdStatus.Visible = held;
        if (held)
            _holdStatus.Text = Loc.GetString($"wg-intimacy-hold-{(view.StartedHold ? "lead" : "follow")}-{view.Hold}");
        _release.Visible = held || view.Posed && (view.Phase != IntimacyPhase.Active || view.Stances.Contains(PairPose.Free));
        _release.Text = Loc.GetString(held ? "wg-intimacy-hold-release" : "wg-intimacy-release-stance");
        _release.ToolTip = held ? Loc.GetString("wg-intimacy-hold-release-hint") : null;

        var key = string.Join('|', new object?[] { view.Stance, view.Embrace, view.AllowEmbrace, view.Layer, string.Join(',', view.Positions),
            string.Join(',', view.Stances), string.Join(',', view.Holds) });
        if (key == _positionKey)
            return;
        _positionKey = key;
        _positions.Clear();
        _moves.Clear();
        _positions.AddItem(Loc.GetString("wg-intimacy-position"), -1);
        _positions.SetItemDisabled(0, true);

        void Add(string label, Func<IntimacyRequest> request)
        {
            _positions.AddItem(label, _moves.Count);
            _moves.Add(request);
        }

        foreach (var change in view.Positions)
            Add(Loc.GetString($"wg-intimacy-position-{change}"),
                () => new IntimacyRequest(Revision, IntimacyCommand.Position, position: change));
        foreach (var stance in view.Stances)
        {
            if (stance != view.Stance)
                Add(PoseLabel(stance), () => new IntimacyRequest(Revision, IntimacyCommand.Arrange, stance: stance,
                    embrace: view.Embrace && view.AllowEmbrace && CanEmbrace(stance)));
        }
        if (view.Stances.Contains(view.Stance) && CanEmbrace(view.Stance) && (view.AllowEmbrace || view.Embrace))
            Add(Loc.GetString(view.Embrace ? "wg-intimacy-hold-stop" : "wg-intimacy-hold"),
                () => new IntimacyRequest(Revision, IntimacyCommand.Arrange, stance: view.Stance, embrace: !view.Embrace));
        foreach (var hold in view.Holds)
            Add(Loc.GetString($"wg-intimacy-hold-action-{hold}"),
                () => new IntimacyRequest(Revision, IntimacyCommand.SetHold, hold: hold));
        if (view.Layer is { } current)
        {
            foreach (var layer in Enum.GetValues<InteractionLayer>())
            {
                if (layer != current)
                    Add(Loc.GetString($"wg-intimacy-layer-{layer}"),
                        () => new IntimacyRequest(Revision, IntimacyCommand.SetLayer, layer: layer));
            }
        }
        _positions.SelectId(-1);
        _positions.Visible = _moves.Count > 0;
    }

    private static bool CanEmbrace(PairPose pose) =>
        pose is not (PairPose.Kneeling or PairPose.AllFours or PairPose.Leaning or PairPose.Embrace);

    private void Release()
    {
        if (_view is not { } view)
            return;
        _send(new IntimacyRequest(Revision, view.Hold != PartnerHold.None ? IntimacyCommand.ReleaseHold
            : view.Phase == IntimacyPhase.Active ? IntimacyCommand.Arrange : IntimacyCommand.ReleaseStance));
    }

    /// <summary>The kind of action that suits the moment.</summary>
    private IntimacyGroup Mood(IntimacyView view)
    {
        if (view.Action is { } id)
            return _proto.Index<IntimacyActionPrototype>(id).Group;
        return view.Arousal < 10 ? IntimacyGroup.Friendly : view.Arousal < 30 ? IntimacyGroup.Affection : view.Arousal < 70 ? IntimacyGroup.Touch : IntimacyGroup.Intimate;
    }

    /// <summary>A few actions that fit the current pose, held gear, favorites and mood, at most two per category.</summary>
    private void Suggest(IntimacyView view)
    {
        _next.RemoveAllChildren();
        _suggested.Clear();
        var choices = view.Choices ?? Array.Empty<string>();
        _next.Visible = !view.Paused && choices.Length > 0;
        if (!_next.Visible)
            return;

        var mood = Mood(view);
        int Score(IntimacyActionPrototype action)
        {
            var score = _favorites.Contains(action.ID) ? 4 : 0;
            if (action.Stance != PairPose.Free && action.Stance == view.Stance)
                score += 3;
            if (action.Gear != InteractionGear.None)
                score += 3;
            if (action.Pose != InteractionPose.Any)
                score += 2;
            if (action.SpeciesAction)
                score++;
            if (action.Group == mood)
                score += 2;
            // Offer the next step up, except from a friendly action in progress.
            if ((mood != IntimacyGroup.Friendly || view.Action == null) && mood.Rank() < IntimacyGroup.Internal.Rank()
                && action.Group.Rank() == mood.Rank() + 1)
                score += 3;
            if (action.Group == IntimacyGroup.Aftercare)
                score += view.RecoverySeconds > 0 ? 5 : -5;
            return _recent.Contains(action.ID) ? score - 3 : score;
        }

        var ranked = choices.Select(id => _proto.Index<IntimacyActionPrototype>(id))
            .OrderByDescending(Score).ThenBy(a => a.ID, StringComparer.Ordinal);
        var perGroup = new Dictionary<IntimacyGroup, int>();
        foreach (var action in ranked)
        {
            if (_next.ChildCount == SuggestionCount)
                break;
            var used = perGroup.GetValueOrDefault(action.Group);
            if (used == 2)
                continue;
            perGroup[action.Group] = used + 1;
            var chip = Key($"Next{action.ID}", GroupIcon(action.Group), Loc.GetString(action.Name), Rose);
            chip.ToolTip = Details(action);
            chip.OnPressed += _ => Start(action.ID);
            _suggested[action.ID] = chip;
            _next.AddChild(chip);
        }

        if (view.Phase != IntimacyPhase.Active || view.Single)
            return;
        var more = Key("MoreActions", "layer-group", Loc.GetString(_changing ? "wg-intimacy-back" : "wg-intimacy-more"));
        more.OnPressed += _ =>
        {
            SwitchBrowser(!_changing);
            Suggest(_view!);
        };
        _next.AddChild(more);
    }
}
