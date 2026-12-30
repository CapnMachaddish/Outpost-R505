using System.Linq;
using System.Numerics;
using Content.Client._WG.ChatFont;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Intimacy;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Intimacy;

/// <summary>One scene panel for every phase. The catalogue opens below it and the exits stay in the bottom row.</summary>
internal sealed partial class IntimacyWindow : DefaultWindow
{
    private static readonly Color Rose = Color.FromHex("#FFA4BF");
    private static readonly Color Mint = Color.FromHex("#7DD8BF");
    private static readonly Color Muted = Color.FromHex("#C3B9C9");
    private readonly IPrototypeManager _proto;
    private readonly Action<IntimacyRequest> _send;
    private readonly Label _partner = Heading();
    private readonly Label _mood = new() { Name = "PartnerMood", Modulate = Lilac, ToolTip = Loc.GetString("wg-intimacy-mood-hint") };
    private readonly Label _phase = new() { Modulate = Rose };
    private readonly Label _clock = new() { MinWidth = 56 };
    private readonly Label _heart = Icon("heart-pulse", Rose, 16);
    private readonly Label _arousal = new();
    private readonly Label _pleasure = new() { Name = "Pleasure" };
    private readonly ProgressBar _pleasureBar = Meter(Rose);
    private readonly Label _stamina = new();
    private readonly Label _recovery = new() { Modulate = Muted };
    private readonly Label _stage = new();
    private readonly Label _climaxTimer = new() { Name = "ClimaxCountdown", Modulate = Rose };
    private float _climaxRemaining;
    private readonly Label _reserve = new() { Modulate = Mint };
    internal bool IsAttached => _view?.Phase == IntimacyPhase.Attached;
    private readonly RichTextLabel _notice = new() { Modulate = Mint };
    private readonly ProgressBar _arousalBar = Meter(Lilac);
    private readonly ProgressBar _staminaBar = Meter(Mint);
    private readonly ProgressBar _timeBar = Meter(Rose, 3);
    private readonly ProgressBar _beat = Meter(Mint, 5);
    private readonly BoxContainer _vitals = Row(14);
    private readonly BoxContainer _body = Column(7);
    private readonly ScrollContainer _scroll = Pane("ActionList");
    private readonly BoxContainer _footer = Row(8);
    private readonly BoxContainer _status = Column(3);
    private readonly WGWarnButton _block = new() { Name = "BlockRound", MinHeight = 34, Modulate = Rose };
    private readonly Button _exit = new() { Name = "EndSession", MinHeight = 34 };
    private IntimacyView? _view;
    private readonly CheckBox _share = new() { Name = "ShareNearby" };
    private readonly CheckBox _discreet = new() { Name = "Discreet", Text = Loc.GetString("wg-intimacy-discreet") };
    private float _remaining;
    private float _duration;
    private float _delay;
    private int _lastSecond = -1;

    public int Revision => _view?.Revision ?? 0;

    private readonly IConfigurationManager _config;
    private readonly IGameTiming _timing;

    public IntimacyWindow(IPrototypeManager proto, IConfigurationManager config, IEntityManager entities,
        IPlayerManager player, IGameTiming timing, Action<IntimacyRequest> send)
    {
        _entities = entities;
        _player = player;
        _timing = timing;
        _proto = proto;
        _send = send;
        _config = config;
        _favorites.UnionWith(config.GetCVar(InteractionPreferences.Favorites).Split(',', StringSplitOptions.RemoveEmptyEntries));
        Name = "PrivateInteraction";
        Title = Loc.GetString("wg-intimacy-title");
        MinSize = new Vector2(600, 660);
        SetSize = new Vector2(680, 720);

        var page = Column(6);
        page.Margin = new Thickness(10);
        Contents.AddChild(page);
        var header = Row(9);
        header.AddChild(Icon("lock", Muted));
        header.AddChild(_partner);
        header.AddChild(_mood);
        header.AddChild(_share);
        header.AddChild(_discreet);
        header.AddChild(Icon("clock", Muted));
        header.AddChild(_clock);
        page.AddChild(header);
        _timeBar.Name = "TimeLeft";
        page.AddChild(_timeBar);
        _arousal.ToolTip = Loc.GetString("wg-intimacy-arousal-hint");
        _pleasure.ToolTip = Loc.GetString("wg-intimacy-pleasure-hint");
        _vitals.AddChild(Vital(Icon("heart", Lilac, 15), _arousal, _arousalBar));
        _vitals.AddChild(Vital(_heart, _pleasure, _pleasureBar));
        _vitals.AddChild(Vital(Icon("bolt", Mint, 15), _stamina, _staminaBar));
        _status.AddChild(_vitals);
        var reserves = Row(14);
        reserves.AddChild(_reserve);
        reserves.AddChild(_recovery);
        _status.AddChild(reserves);
        _status.AddChild(_stage);
        page.AddChild(Plate(_status));
        // A fixed height keeps the controls below from moving when a reaction arrives.
        var notices = new Control { MinHeight = 36, MaxHeight = 36, RectClipContent = true };
        notices.AddChild(_notice);
        page.AddChild(notices);
        BuildScene();
        var finish = Column(4);
        finish.AddChild(_climaxTimer);
        finish.AddChild(_finishRow);
        _finishPlate = Plate(finish, Lilac);
        page.AddChild(Plate(_scene, Rose));
        page.AddChild(_finishPlate);
        BuildBrowser();
        page.AddChild(_tabs);
        page.AddChild(_filters);
        _scroll.AddChild(_body);
        page.AddChild(_scroll);

        var bottom = Row(8);
        _footer.HorizontalExpand = true;
        bottom.AddChild(_footer);
        _exit.Text = Loc.GetString("wg-intimacy-end");
        _exit.OnPressed += _ => Close();
        _share.OnPressed += _ => _send(new IntimacyRequest(Revision, _view?.MineShareNearby == true
            ? IntimacyCommand.UnshareNearby : IntimacyCommand.ShareNearby));
        _discreet.OnPressed += _ => _send(new IntimacyRequest(Revision, IntimacyCommand.Discreet));
        _block.Text = Loc.GetString("wg-intimacy-block");
        _block.ToolTip = Loc.GetString("wg-intimacy-block-hint");
        _block.Warning = Loc.GetString("wg-intimacy-block-warning");
        _block.OnConfirmed += _ => _send(new IntimacyRequest(Revision, IntimacyCommand.Block));
        bottom.AddChild(_block);
        bottom.AddChild(_exit);
        page.AddChild(bottom);
    }

    private static ScrollContainer Pane(string name) => new()
    {
        Name = name, VerticalExpand = true, HorizontalExpand = true, HScrollEnabled = false,
    };

    private static BoxContainer Row(int gap) => new() { SeparationOverride = gap };

    private static BoxContainer Column(int gap) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = gap,
        HorizontalExpand = true,
    };

    private static Label Heading() => new()
    {
        ClipText = true,
        HorizontalExpand = true,
        StyleClasses = { "LabelHeading" },
    };

    private static Label Icon(string name, Color color, int size = 12)
    {
        var label = WGFontAwesome.Label(name, size);
        label.Modulate = color;
        label.VerticalAlignment = VAlignment.Center;
        return label;
    }

    private static ProgressBar Meter(Color color, int height = 7) => new()
    {
        MinValue = 0, MaxValue = 100, MinHeight = height, MaxHeight = height,
        HorizontalExpand = true,
        BackgroundStyleBoxOverride = new StyleBoxFlat { BackgroundColor = Color.FromHex("#443847") },
        ForegroundStyleBoxOverride = new StyleBoxFlat { BackgroundColor = color },
    };

    private static PanelContainer Plate(Control content, Color? accent = null)
    {
        var box = new StyleBoxFlat
        {
            BackgroundColor = Color.FromHex("#241F2A"),
            BorderColor = accent ?? Color.FromHex("#534151"),
            BorderThickness = accent == null ? new Thickness(1) : new Thickness(3, 0, 0, 0),
        };
        box.SetContentMarginOverride(StyleBox.Margin.All, 9);
        var plate = new PanelContainer { PanelOverride = box, HorizontalExpand = true };
        plate.AddChild(content);
        return plate;
    }

    private static BoxContainer Vital(Label icon, Label title, ProgressBar bar)
    {
        var row = Row(7);
        row.HorizontalExpand = true;
        bar.VerticalAlignment = VAlignment.Center;
        row.AddChild(icon);
        row.AddChild(title);
        row.AddChild(bar);
        return row;
    }

    /// <summary>Animate locally between authoritative snapshots. Countdown expiry never commits an action.</summary>
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_view == null)
            return;

        if (_climaxTimer.Visible)
        {
            var next = Math.Max(0, _climaxRemaining - args.DeltaSeconds);
            if (Math.Ceiling(next) != Math.Ceiling(_climaxRemaining))
                ShowCountdown(_view, next);
            _climaxRemaining = next;
        }
        if (!_view.Paused)
            _remaining = Math.Max(0, _remaining - args.DeltaSeconds);
        _timeBar.Value = Math.Clamp(100 * _remaining / _duration, 0, 100);
        var second = (int) Math.Ceiling(_remaining);
        if (second != _lastSecond)
        {
            _clock.Text = Loc.GetString("wg-intimacy-seconds", ("seconds", second));
            _lastSecond = second;
        }

        _delay = Math.Max(0, _delay - args.DeltaSeconds);
        if (_delay == 0 && !_view.Paused && !_view.Single && _queued is { } queued)
        {
            _queued = null;
            Start(queued);
        }

        AdvanceTuning(args.DeltaSeconds);

        if (_view.Phase == IntimacyPhase.Active && !_view.Paused)
        {
            var beats = Math.Max(0f, (float) (_timing.CurTime - _view.Started).TotalMilliseconds) / _view.IntervalMs;
            _heart.Modulate = Rose.WithAlpha(0.65f + 0.35f * MathF.Cos(beats * MathF.Tau));
            _beat.Value = (beats - MathF.Floor(beats)) * 100;
            foreach (var bar in _running)
            {
                bar.Value = Math.Min(beats, 1f) * 100;
            }
        }
    }

    /// <summary>Each section rebuilds only when its own contents change, so open menus and armed warnings survive updates.</summary>
    public void UpdateView(IntimacyView view)
    {
        var old = _view;
        var choices = view.Choices ??= old?.Choices ?? Array.Empty<string>();
        if (old == null)
            _intensity = view.PreferredIntensity;

        // Pace, pose, sharing and pause changes leave the catalogue and a queued start alone.
        var switched = old == null || old.Phase != view.Phase || old.Action != view.Action;
        // One done once keeps the list, its place in it and what was picked to follow.
        var listed = old != null && Listed(old) && Listed(view);
        if (switched)
        {
            if (!listed)
                _queued = null;
            if (_changing)
            {
                _changing = false;
                _page = Page.Actions;
            }
            if (view.Phase == IntimacyPhase.Active && view.Action is { } id && !view.PartnerInitiated)
                Remember(id);
            _heart.Modulate = Rose;
        }
        // It goes on for a climax, which nothing picked to follow may cut off.
        else if (old!.Single && !view.Single)
            _queued = null;

        UpdateHistory(view);
        _view = view;
        if (_page == Page.Anatomy && _tabs.Visible)
            RefreshAnatomy();
        _remaining = view.SecondsLeft;
        if (switched || _remaining > _duration)
            _duration = Math.Max(1, _remaining);
        _delay = view.StartDelay;
        UpdateStatus(view);
        UpdateScene(view, old == null || !ReferenceEquals(old.Choices, choices));
        UpdateFinish(view);

        var key = BodyKey(view);
        var history = _page == Page.Recent && view.Notice != null;
        if (key != _bodyKey || history || !ReferenceEquals(old?.Choices, choices))
        {
            _bodyKey = key;
            if (switched && !listed)
                _scroll.SetScrollValue(Vector2.Zero);
            RenderSession(view);
        }

        ShowRunning(view);
    }

    /// <summary>Whether the list of actions is open by itself.</summary>
    private static bool Listed(IntimacyView view) => view.Phase == IntimacyPhase.Idle || view.Single;

    private string _bodyKey = string.Empty;

    private static string BodyKey(IntimacyView v) => string.Join('|', new object?[] { v.Phase, v.Single, v.Action, v.Paused, v.MyPause,
        v.Continuity, v.Pace, v.Intensity, v.PartnerInitiated, v.Discreet, v.Focus, v.PartnerFocus, v.NextFocus,
        v.NextPartnerFocus, v.Sensitivity, v.ArousalSensitivity, v.CanSwitchKnot, v.SkipKnot,
        v.Phase == IntimacyPhase.Attached ? 0 : v.KnotSeconds, v.CanHoldHands, v.MutualTouch, v.Equipment, v.WornBelt,
        v.LockedBelt, v.HoldingKey, v.CanUnlockPartner, v.CanWipe, v.CanReleaseFluid, v.PregnancyStage,
        v.EggsRemaining, v.LayProblem, v.WaitSeconds > 0, string.Join(',', v.Blocked),
        string.Join(',', v.RoundBlocks.Select(block => block.Id)) });

    private void UpdateStatus(IntimacyView view)
    {
        _reserve.Visible = view.Capacity >= 0;
        _reserve.Text = Loc.GetString("wg-intimacy-reserve", ("value", view.Reserve), ("max", view.Capacity));
        _block.Visible = !view.Solo;
        _clock.Visible = _timeBar.Visible = !Listed(view);
        _discreet.Pressed = view.MineDiscreet;
        _discreet.ToolTip = Loc.GetString("wg-intimacy-discreet-hint");
        _share.Pressed = view.MineShareNearby;
        _share.Disabled = view.Discreet;
        _share.Text = Loc.GetString(view.MineShareNearby
            ? view.Solo || view.PartnerShareNearby ? "wg-intimacy-share-active" : "wg-intimacy-share-wait"
            : view.PartnerShareNearby ? "wg-intimacy-share-offer" : "wg-intimacy-share");
        _share.ToolTip = Loc.GetString(view.Solo ? "wg-intimacy-share-solo" : "wg-intimacy-share-hint");
        _partner.Text = _partner.ToolTip = view.Partner;
        _mood.Visible = view.PartnerMood != null;
        if (view.PartnerMood is { } mood)
            _mood.Text = Loc.GetString($"wg-intimacy-mood-{mood}");
        _arousal.Text = Loc.GetString("wg-intimacy-arousal", ("value", view.Arousal));
        _arousalBar.Value = view.Arousal;
        _pleasure.Text = Loc.GetString("wg-intimacy-pleasure", ("value", view.Pleasure));
        _pleasureBar.Value = view.Pleasure;
        _vitals.GetChild(2).Visible = view.Stamina >= 0;
        _stamina.Text = Loc.GetString("wg-intimacy-stamina", ("value", view.Stamina));
        _staminaBar.Value = Math.Max(0, view.Stamina);
        _recovery.Visible = view.RecoverySeconds > 0;
        _recovery.Text = Loc.GetString("wg-intimacy-recovery", ("seconds", view.RecoverySeconds));
        _stage.Visible = view.PregnancyStage > 0;
        _stage.Text = view.EggsRemaining > 0
            ? Loc.GetString("wg-intimacy-egg-status", ("count", view.EggsRemaining), ("seconds", view.NextEggSeconds))
            : Loc.GetString("wg-intimacy-stage", ("stage", view.PregnancyStage));
    }

    private void RenderSession(IntimacyView view)
    {
        _tabs.Visible = Listed(view) || _changing;
        _filters.Visible = false;
        _body.RemoveAllChildren();
        Footer(view);
        if (_tabs.Visible)
        {
            Browse();
            return;
        }

        if (view.Action != null)
        {
            var action = _proto.Index<IntimacyActionPrototype>(view.Action);
            var description = new RichTextLabel { Name = "ActionDescription", Modulate = IntensityColor(view.Intensity) };
            var text = ActionLine(view, action, view.Pace, view.Intensity, view.PartnerInitiated);
            description.SetMessage(FormattedMessage.FromMarkupOrThrow(IntensityMarkup(text, view.Intensity)), WGChatFontTags.Allowed);
            _body.AddChild(description);
            _body.AddChild(new Label { Text = Effects(action, view.PartnerInitiated), Modulate = Muted });
            if (view.Focus != GenitalSlotFlags.None)
                Note("wg-intimacy-my-focus", ("site", SiteName(view.Focus)));
            if (view.PartnerFocus != GenitalSlotFlags.None)
                Note("wg-intimacy-other-focus", ("site", SiteName(view.PartnerFocus)));
        }

        if (view.Discreet)
            Note("wg-intimacy-discreet-on");
        if (view.Paused)
            Note(view.MyPause ? "wg-intimacy-my-pause" : "wg-intimacy-other-pause");
        if (view.Phase == IntimacyPhase.Active && !view.Paused)
        {
            if (view.KnotSeconds > 0)
                Note("wg-intimacy-knot-preview", ("seconds", view.KnotSeconds));
            if (view.CanSwitchKnot)
                ControlButton(view.SkipKnot ? "wg-intimacy-enable-knot" : "wg-intimacy-skip-knot",
                    IntimacyCommand.ToggleKnot);
        }
        if (view.Phase != IntimacyPhase.Attached)
            return;

        Note("wg-intimacy-tethered");
        if (!view.CanHoldHands)
            return;
        Note(view.MutualTouch ? "wg-intimacy-mutual" : "wg-intimacy-mutual-hint");
        ControlButton(view.MutualTouch ? "wg-intimacy-rest-hands" : "wg-intimacy-join-hands",
            view.MutualTouch ? IntimacyCommand.AttachedRest : IntimacyCommand.AttachedTouch);
    }

    /// <summary>Pause and both ways to end an action stay outside the scroll area, even while browsing.</summary>
    private void Footer(IntimacyView view)
    {
        _footer.RemoveAllChildren();
        if (view.Phase == IntimacyPhase.Attached)
            Decision("wg-intimacy-release", IntimacyCommand.Stop);
        if (view.Phase != IntimacyPhase.Active)
            return;

        PauseControl(view);
        if (!view.Solo)
            Decision("wg-intimacy-settle", IntimacyCommand.Settle, Color.White, "wg-intimacy-settle-hint");
        Decision("wg-intimacy-stop", IntimacyCommand.Stop, tip: view.Solo ? null : "wg-intimacy-stop-hint");
    }

    private void Note(string key, params (string, object)[] args)
    {
        var label = new RichTextLabel();
        label.SetMessage(Loc.GetString(key, args));
        _body.AddChild(label);
    }

    private void Decision(string key, IntimacyCommand command, Color? color = null, string? tip = null)
    {
        var button = new Button
        {
            Name = $"Decision{command}",
            Text = Loc.GetString(key),
            ToolTip = tip == null ? null : Loc.GetString(tip),
            HorizontalExpand = true,
            MinHeight = 34,
            Modulate = color ?? Rose,
        };
        button.OnPressed += _ => _send(new IntimacyRequest(Revision, command));
        _footer.AddChild(button);
    }

    private void Warn(string key, string warning, IntimacyCommand command)
    {
        var button = new WGWarnButton { Text = Loc.GetString(key), Warning = Loc.GetString(warning) };
        button.OnConfirmed += _ => _send(new IntimacyRequest(Revision, command));
        _body.AddChild(button);
    }
}
