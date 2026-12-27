using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._WG.QuickSignals;
using Content.Shared.Chat;
using Content.Shared.Ghost;
using Content.Shared.Radio;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Input.Binding;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.QuickSignals;

/// <summary>
/// The client's side of quick signals: the key opens the wheel under the mouse, and signals picked up over shortband
/// stack as notices on the screen, with a tone and a line in the chat log. Locating signals are also
/// kept as marks for the radar (<c>ShuttleNavControl.QuickSignals.cs</c>).
/// </summary>
public sealed partial class WGQuickSignalClientSystem : EntitySystem
{
    [Dependency] private IClyde _display = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Older notices are dropped past this many.</summary>
    private const int MaxChips = 4;

    /// <summary>Seconds between two tones, however many signals come in.</summary>
    private const float SoundGap = 1.5f;

    /// <summary>This many signals inside <see cref="BusyWindow"/> seconds make the channel busy, and routine ones fold.</summary>
    public const int BusyAfter = 3;

    /// <summary>Just under three of the server's default cooldowns, so one sender alone never makes it busy.</summary>
    private const float BusyWindow = 14.5f;

    private const string Channel = "Traffic";

    private readonly List<WGQuickSignalChip> _chips = new();
    private readonly List<WGQuickSignalMark> _marks = new();

    /// <summary>Seconds since each signal shown lately came in.</summary>
    private readonly List<float> _recent = new();

    private WGQuickSignalBusyChip? _busy;

    /// <summary>Whether the server last said this player has a crew, and whether they have set signals to go to it alone.</summary>
    private bool _inCrew;
    private bool _crewOnly;
    private BoxContainer? _stack;
    private WGQuickSignalWheel? _wheel;
    private float _sinceSound = SoundGap;

    /// <summary>Notices on screen now, oldest first.</summary>
    public IReadOnlyList<WGQuickSignalChip> Chips => _chips;

    /// <summary>Routine signals a busy channel has folded into one notice, while that is up.</summary>
    public int Folded => _busy?.Count ?? 0;

    /// <summary>
    /// Where the locating signals this player received came from, for radars to draw. They are kept here, by the
    /// player who was sent them, so a radar shows them to nobody else.
    /// </summary>
    public IReadOnlyList<WGQuickSignalMark> Marks => _marks;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<WGQuickSignalEvent>(Receive);
        SubscribeNetworkEvent<WGQuickSignalCrewEvent>(OnCrew);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnDetached);

        InitializeHeads();

        CommandBinds.Builder
            .Bind(WGQuickSignalKeys.WGOpenQuickSignals, InputCmdHandler.FromDelegate(_ => ToggleWheel()))
            .Register<WGQuickSignalClientSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGQuickSignalClientSystem>();
        ShutdownHeads();
        _wheel?.Close();
        Clear();
        _stack?.Orphan();
        _stack = null;
    }

    private void OnDetached(LocalPlayerDetachedEvent args)
    {
        _wheel?.Close();
        _inCrew = false;
        _crewOnly = false;
    }

    private void OnCrew(WGQuickSignalCrewEvent msg)
    {
        _inCrew = msg.InCrew;
        _crewOnly &= _inCrew;
        _wheel?.SetCrew(_inCrew, _crewOnly);
    }

    /// <summary>Opens the signal wheel under the mouse, or closes it if it is open.</summary>
    public void ToggleWheel()
    {
        if (_wheel != null)
        {
            _wheel.Close();
            return;
        }

        if (_player.LocalEntity == null)
            return;

        var wheel = new WGQuickSignalWheel(_prototype, _inCrew, _crewOnly);
        wheel.OnPicked += id => RaiseNetworkEvent(new WGQuickSignalSendEvent { Signal = id, CrewOnly = _crewOnly });
        wheel.OnCrewOnly += crewOnly => _crewOnly = crewOnly;
        wheel.OnClose += () =>
        {
            if (_wheel == wheel)
                _wheel = null;
        };
        _wheel = wheel;
        RaiseNetworkEvent(new WGQuickSignalCrewRequestEvent());
        wheel.OpenCenteredAt(_input.MouseScreenPosition.Position / _display.ScreenSize);
    }

    /// <summary>
    /// Shows a signal the server sent, the player's own among them. A ghost, who hears every radio, gets the chat line
    /// only. Once the channel is busy, a routine signal from outside the
    /// crew folds into one silent notice.
    /// </summary>
    public void Receive(WGQuickSignalEvent notice)
    {
        if (!_prototype.TryIndex(notice.Signal, out var signal))
            return;

        if (notice.Own || _cfg.GetCVar(WGQuickSignalCVars.Chat))
            WriteChat(notice, signal);

        if (_player.LocalEntity is { } local && HasComp<GhostComponent>(local))
            return;

        if (!notice.Own)
        {
            if (_recent.Count >= BusyAfter && !signal.Urgent && !notice.Crew)
            {
                Fold(notice, signal);
                return;
            }

            _recent.Add(0f);
        }

        PopUp(notice, signal);

        if ((notice.Own || _sinceSound >= SoundGap) && _cfg.GetCVar(WGQuickSignalCVars.Sound))
        {
            _sinceSound = 0f;
            _audio.PlayGlobal(signal.Sound, Filter.Local(), false, signal.Sound.Params.AddVolume(-6f));
        }

        Show(notice, signal);
    }

    /// <summary>Puts a notice up, or counts a repeat on the one already up for this sender and signal.</summary>
    public void Show(WGQuickSignalEvent notice, WGQuickSignalPrototype signal)
    {
        if (notice.Located && !notice.Own)
            Mark(notice, signal);

        foreach (var shown in _chips)
        {
            if (shown.Signal != signal.ID || shown.Source != notice.Source || shown.Ship != notice.Ship ||
                shown.CrewOnly != notice.CrewOnly)
                continue;

            shown.Repeat(notice);
            return;
        }

        var chip = new WGQuickSignalChip(notice, signal);
        EnsureStack().AddChild(chip);
        chip.SetPositionInParent(0);
        _chips.Add(chip);

        while (_chips.Count > MaxChips)
            Remove(_chips[0]);
    }

    /// <summary>Counts a signal on the busy notice. A locating one still goes on the radar.</summary>
    private void Fold(WGQuickSignalEvent notice, WGQuickSignalPrototype signal)
    {
        if (notice.Located)
            Mark(notice, signal);

        if (_busy == null)
        {
            _busy = new WGQuickSignalBusyChip(_prototype.Index<RadioChannelPrototype>(Channel).Color);
            EnsureStack().AddChild(_busy);
        }

        _busy.Add();
    }

    /// <summary>Marks a locating signal for radars, in place of the mark this sender's last one left.</summary>
    private void Mark(WGQuickSignalEvent notice, WGQuickSignalPrototype signal)
    {
        _marks.RemoveAll(old => old.Signal == signal.ID && old.Source == notice.Source);

        var sender = notice.Ship == null
            ? notice.Sender
            : Loc.GetString("wg-quick-signal-from-ship", ("sender", notice.Sender), ("ship", notice.Ship));
        _marks.Add(new WGQuickSignalMark
        {
            Signal = signal.ID,
            Source = notice.Source,
            Label = Loc.GetString("wg-quick-signal-radar", ("signal", Loc.GetString(signal.Name)), ("sender", sender)),
            Color = signal.Color,
            Position = notice.Position,
            Map = notice.Map,
        });
    }

    private void WriteChat(WGQuickSignalEvent notice, WGQuickSignalPrototype signal)
    {
        var channel = _prototype.Index<RadioChannelPrototype>(Channel);
        var name = Loc.GetString(signal.Name);
        var sender = notice.Ship == null
            ? notice.Sender
            : Loc.GetString("wg-quick-signal-from-ship", ("sender", notice.Sender), ("ship", notice.Ship));

        var channelName = notice.CrewOnly
            ? Loc.GetString("wg-quick-signal-channel-crew", ("channel", channel.LocalizedName))
            : channel.LocalizedName;
        var key = notice.Located ? "wg-quick-signal-chat-located" : "wg-quick-signal-chat";

        var wrapped = Loc.GetString(key,
            ("color", channel.Color.ToHex()),
            ("channel", $"\\[{channelName}\\]"),
            ("sender", FormattedMessage.EscapeText(sender)),
            ("signalColor", signal.Color.ToHex()),
            ("signal", name),
            ("x", $"{notice.Position.X:0}"),
            ("y", $"{notice.Position.Y:0}"));

        var message = new ChatMessage(ChatChannel.Radio, name, wrapped, NetEntity.Invalid, null) { WgRadioChannel = channel.ID };
        _ui.GetUIController<ChatUIController>().ProcessChatMessage(message, speechBubble: false);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_sinceSound < SoundGap)
            _sinceSound += frameTime;

        UpdateHeads();

        for (var i = _marks.Count - 1; i >= 0; i--)
        {
            _marks[i].Age += frameTime;
            if (_marks[i].Age >= WGQuickSignalMark.Lifetime)
                _marks.RemoveAt(i);
        }

        for (var i = _recent.Count - 1; i >= 0; i--)
        {
            _recent[i] += frameTime;
            if (_recent[i] >= BusyWindow)
                _recent.RemoveAt(i);
        }

        _busy?.Tick(frameTime);
        if (_busy is { Expired: true })
            ClearBusy();

        if (_stack is { Parent: not null, ChildCount: > 0 })
            PlaceStack(_stack);

        if (_chips.Count == 0)
            return;

        Vector2? self = null;
        var map = NetEntity.Invalid;
        if (_player.LocalEntity is { } local && !Deleted(local))
        {
            self = _transform.GetWorldPosition(local);
            if (Transform(local).MapUid is { } mapUid)
                map = GetNetEntity(mapUid);
        }

        for (var i = _chips.Count - 1; i >= 0; i--)
        {
            var chip = _chips[i];
            chip.Tick(frameTime);
            if (chip.Expired)
            {
                Remove(chip);
                continue;
            }

            if (chip.Located)
                Point(chip, chip.Map == map ? self : null);
        }
    }

    /// <summary>Turns the notice's arrow towards the sender as the screen shows the world, whichever way the view is turned.</summary>
    private void Point(WGQuickSignalChip chip, Vector2? self)
    {
        if (self is not { } here)
        {
            chip.SetBearing(null, 0f);
            return;
        }

        var distance = (chip.SenderPosition - here).Length();
        var onScreen = _eye.WorldToScreen(chip.SenderPosition) - _eye.WorldToScreen(here);
        if (onScreen.LengthSquared() < 0.01f)
        {
            chip.SetBearing(null, distance);
            return;
        }

        chip.SetBearing(Vector2.Normalize(onScreen), distance);
    }

    private void Remove(WGQuickSignalChip chip)
    {
        chip.Orphan();
        _chips.Remove(chip);
    }

    private void ClearBusy()
    {
        _busy?.Orphan();
        _busy = null;
    }

    /// <summary>Takes every notice down and every mark off the radars.</summary>
    public void Clear()
    {
        for (var i = _chips.Count - 1; i >= 0; i--)
        {
            Remove(_chips[i]);
        }

        _marks.Clear();
        _recent.Clear();
        _heads.Clear();
        ClearBusy();
    }

    private BoxContainer EnsureStack()
    {
        if (_stack is { Parent: not null })
            return _stack;

        _stack = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            MouseFilter = Control.MouseFilterMode.Ignore,
        };

        _ui.PopupRoot.AddChild(_stack);
        LayoutContainer.SetAnchorPreset(_stack, LayoutContainer.LayoutPreset.TopLeft);
        PlaceStack(_stack);
        return _stack;
    }
}
