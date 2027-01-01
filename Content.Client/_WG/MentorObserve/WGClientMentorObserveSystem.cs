using Content.Shared._WG.MentorObserve;
using Content.Shared.Popups;
using Robust.Client.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Timing;

namespace Content.Client._WG.MentorObserve;

/// <summary>
/// The client side of mentors watching and critters: the asker's prompt and state, the mentor's own visit, the return
/// key (<see cref="WGMentorObserveKeys.WGMentorReturn"/>), and the ping marker a critter shows the asker.
/// </summary>
public sealed partial class WGClientMentorObserveSystem : EntitySystem
{
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public const string PingMarker = "WGMentorPingMarker";

    /// <summary>A mentor's request waiting for this player's answer, as the server last said.</summary>
    public WGMentorVisitPromptEvent? Prompt { get; private set; }

    public WGMentorVisitStateEvent State { get; private set; } = new();

    /// <summary>Raised when the prompt or the state changes.</summary>
    public event Action? Changed;

    /// <summary>Raised when a new request arrives for this player to answer.</summary>
    public event Action? PromptArrived;

    private readonly List<(EntityUid Marker, TimeSpan Until)> _markers = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGMentorVisitStateEvent>(OnState);
        SubscribeNetworkEvent<WGMentorPingEvent>(OnPing);

        // Only taken while on a visit, so the key does nothing (and stays free for other bindings) otherwise.
        CommandBinds.Builder
            .Bind(WGMentorObserveKeys.WGMentorReturn, new PointerInputCmdHandler((_, _, _) =>
            {
                if (State.VisitingTicket == null)
                    return false;

                Return();
                return true;
            }, outsidePrediction: true))
            .Register<WGClientMentorObserveSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGClientMentorObserveSystem>();
    }

    private void OnState(WGMentorVisitStateEvent ev)
    {
        var started = State.VisitingTicket == null && ev.VisitingTicket != null;
        var before = Prompt?.TicketId;
        State = ev;

        // The prompt follows the server: it goes when the request is answered, withdrawn, lapses or the ticket closes.
        Prompt = ev.PromptTicket is { } ticket
            ? new WGMentorVisitPromptEvent { TicketId = ticket, Kind = ev.PromptKind, Animal = ev.PromptAnimal }
            : null;

        if (started)
            ShowReturnKey(ev.VisitingAsGhost);

        if (Prompt != null && Prompt.TicketId != before)
            PromptArrived?.Invoke();

        Changed?.Invoke();
    }

    /// <summary>Tells a mentor who just started a visit which key brings them back, as they have it bound.</summary>
    private void ShowReturnKey(bool ghost)
    {
        if (!_input.TryGetKeyBinding(WGMentorObserveKeys.WGMentorReturn, out var binding))
            return;

        _popup.PopupCursor(Loc.GetString("wg-mentor-return-key-hint", ("key", binding.GetKeyString()), ("ghost", ghost ? "yes" : "no")),
            PopupType.Medium);
    }

    /// <summary>The key bound to Return to body, or null when it has none.</summary>
    public string? ReturnKey()
    {
        return _input.TryGetKeyBinding(WGMentorObserveKeys.WGMentorReturn, out var binding) ? binding.GetKeyString() : null;
    }

    /// <summary>Shows where the critter pointed, to the asker and the mentor alone, for a few seconds.</summary>
    private void OnPing(WGMentorPingEvent ev)
    {
        var coords = GetCoordinates(ev.Coordinates);
        if (!coords.IsValid(EntityManager))
            return;

        _markers.Add((SpawnAttachedTo(PingMarker, coords), _timing.CurTime + MentorObserveRules.PingTime));
        _popup.PopupCoordinates(Loc.GetString("wg-mentor-critter-pinged"), coords, PopupType.Medium);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var now = _timing.CurTime;
        for (var i = _markers.Count - 1; i >= 0; i--)
        {
            if (_markers[i].Until > now)
                continue;

            QueueDel(_markers[i].Marker);
            _markers.RemoveAt(i);
        }
    }

    /// <summary>Asks to watch or join the asker of a ticket; staff may go without asking.</summary>
    public void Request(int ticket, MentorVisitKind kind, string? critter, bool force = false)
    {
        RaiseNetworkEvent(new WGMentorVisitRequestEvent { TicketId = ticket, Kind = kind, Critter = critter, Force = force });
    }

    /// <summary>As the mentor: withdraws a request the asker hasn't answered.</summary>
    public void Cancel(int ticket)
    {
        RaiseNetworkEvent(new WGMentorVisitCancelEvent { TicketId = ticket });
    }

    public void Answer(bool allow)
    {
        if (Prompt is not { } prompt)
            return;

        RaiseNetworkEvent(new WGMentorVisitAnswerEvent { TicketId = prompt.TicketId, Allow = allow });
        Prompt = null;
        Changed?.Invoke();
    }

    /// <summary>As the asker: stop every visit, or only take the critter out.</summary>
    public void EndVisits(bool takeOutOnly)
    {
        RaiseNetworkEvent(new WGMentorVisitEndEvent { TakeOutOnly = takeOutOnly });
    }

    /// <summary>As the mentor: opens a health scan of the player being visited, who is told.</summary>
    public void Scan()
    {
        RaiseNetworkEvent(new WGMentorVisitScanEvent());
    }

    /// <summary>As the mentor: go back to the body, or stop following.</summary>
    public void Return()
    {
        RaiseNetworkEvent(new WGMentorReturnRequestEvent());
    }
}
