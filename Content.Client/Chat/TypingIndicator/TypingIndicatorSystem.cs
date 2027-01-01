using Content.Shared._WG.HideTyping; // WOLFGATE(HideTyping)
using Content.Shared.CCVar;
using Content.Shared.Chat.TypingIndicator;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client.Chat.TypingIndicator;

// Client-side typing system tracks user input in chat box
public sealed partial class TypingIndicatorSystem : SharedTypingIndicatorSystem
{
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedAppearanceSystem _wgAppearance = default!; // WOLFGATE(Performance)

    private readonly TimeSpan _typingTimeout = TimeSpan.FromSeconds(2);
    private TimeSpan _lastTextChange;
    private bool _isClientTyping;
    private bool _isClientChatFocused;
    private (EntityUid Entity, TypingIndicatorState State)? _wgSent; // WOLFGATE(Performance): what the server was last told

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, CCVars.ChatShowTypingIndicator, OnShowTypingChanged);
        Subs.CVar(_cfg, HideTypingCVars.ShowMyTyping, show => { if (!show) ClientUpdateTyping(); }); // WOLFGATE(HideTyping): clear the indicator when turned off
    }

    public void ClientChangedChatText()
    {
        // don't update it if player don't want to show typing indicator
        if (!_cfg.GetCVar(CCVars.ChatShowTypingIndicator))
            return;

        // client typed something - show typing indicator
        _isClientTyping = true;
        ClientUpdateTyping();
        _lastTextChange = _time.CurTime;
    }

    public void ClientSubmittedChatText()
    {
        // don't update it if player don't want to show typing
        if (!_cfg.GetCVar(CCVars.ChatShowTypingIndicator))
            return;

        // client submitted text - hide typing indicator
        _isClientTyping = false;
        ClientUpdateTyping();
    }

    public void ClientChangedChatFocus(bool isFocused)
    {
        // don't update it if player don't want to show typing
        if (!_cfg.GetCVar(CCVars.ChatShowTypingIndicator))
            return;

        // client submitted text - hide typing indicator
        _isClientChatFocused = isFocused;
        ClientUpdateTyping();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_time.IsFirstTimePredicted)
            return;

        // check if client didn't changed chat text box for a long time
        if (_isClientTyping)
        {
            var dif = _time.CurTime - _lastTextChange;
            if (dif > _typingTimeout)
            {
                // client didn't typed anything for a long time - change indicator
                _isClientTyping = false;
                ClientUpdateTyping();
            }
        }
    }

    private void ClientUpdateTyping()
    {
        // check if player controls any pawn
        if (_playerManager.LocalEntity == null)
            return;
		
        var state = TypingIndicatorState.None;
        if (_isClientChatFocused)
            state = _isClientTyping ? TypingIndicatorState.Typing : TypingIndicatorState.Idle;

        if (!_cfg.GetCVar(HideTypingCVars.ShowMyTyping)) // WOLFGATE(HideTyping): the player chose not to show it
            state = TypingIndicatorState.None; // WOLFGATE(HideTyping)

        // WOLFGATE(Performance) START: every key pressed in chat sent the same state again
        // Sent again all the same if the indicator shows something else, as after the server cleared it.
        var body = _playerManager.LocalEntity.Value;
        var shown = TypingIndicatorState.None;
        if (TryComp(body, out AppearanceComponent? look)
            && _wgAppearance.TryGetData<TypingIndicatorState>(body, TypingIndicatorVisuals.State, out var applied, look))
            shown = applied;

        if (_wgSent == (body, state) && shown == state)
            return;

        _wgSent = (body, state);
        // WOLFGATE END

        // send a networked event to server
        RaisePredictiveEvent(new TypingChangedEvent(state));
    }

    private void OnShowTypingChanged(bool showTyping)
    {
        // hide typing indicator immediately if player don't want to show it anymore
        if (!showTyping)
        {
            _isClientTyping = false;
            ClientUpdateTyping();
        }
    }
}
