using Content.Server.Popups;
using Content.Shared._WG.VerbHotkeys;
using Content.Shared.GameTicking;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.VerbHotkeys;

/// <summary>Holds verb hotkeys to their limits and runs the verb, logged as one picked from the menu.</summary>
public sealed partial class WGVerbHotkeySystem : SharedWGVerbHotkeySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PopupSystem _popup = default!;

    /// <summary>How much sooner than the client's own wait a press may arrive, for uneven connections.</summary>
    private static readonly TimeSpan Slack = TimeSpan.FromSeconds(0.15);

    private readonly Dictionary<NetUserId, TimeSpan> _next = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _next.Clear());
    }

    protected override bool TryUse(ICommonSession session)
    {
        var now = _timing.RealTime;
        var next = _next.GetValueOrDefault(session.UserId);
        if (!TryTakeTurn(now, ref next))
            return false;

        _next[session.UserId] = next;
        return true;
    }

    /// <summary>
    /// Whether a press at this time may run, and when the one after it is due. An early press doesn't bring the next one
    /// forward, so presses come to no more than one each <see cref="SharedWGVerbHotkeySystem.Cooldown"/>.
    /// </summary>
    public static bool TryTakeTurn(TimeSpan now, ref TimeSpan next)
    {
        if (now < next - Slack)
            return false;

        next = (now > next ? now : next) + Cooldown;
        return true;
    }

    protected override void Run(EntityUid user, EntityUid target, Verb? verb, string name)
    {
        // The player's own client has run a client side verb already.
        if (verb is { ClientExclusive: true })
            return;

        if (verb == null)
        {
            _popup.PopupEntity(Loc.GetString("wg-verb-hotkey-none", ("verb", name)), target, user);
            return;
        }

        if (verb.ConfirmationPopup)
        {
            _popup.PopupEntity(Loc.GetString("wg-verb-hotkey-confirm", ("verb", verb.Text)), target, user);
            return;
        }

        Verbs.ExecuteVerb(verb, user, target);
    }
}
