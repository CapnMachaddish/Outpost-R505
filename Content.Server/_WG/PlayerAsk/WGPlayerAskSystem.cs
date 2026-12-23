using System.Linq;
using Content.Shared._WG.PlayerAsk;
using Content.Shared.ActionBlocker;
using Content.Shared.Alert;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.PlayerAsk;

/// <summary>Asks a player something through an alert they click to agree, with a time limit.</summary>
public sealed partial class WGPlayerAskSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>How long someone whose question ran out or was withdrawn waits before asking the same player again.</summary>
    private static readonly TimeSpan AskAgain = TimeSpan.FromSeconds(10);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAskedComponent, WGAskAlertEvent>(OnAlertClicked);
    }

    /// <summary>
    /// Shows the question. Its alert needs <see cref="WGAskAlertEvent"/> as its click event, and a yes comes back as
    /// <see cref="WGAskAcceptedEvent"/> on the asker. Fails while the player has the same question from someone, unless
    /// <paramref name="queue"/> lets it wait behind theirs.
    /// </summary>
    public bool TryAsk(EntityUid asker, EntityUid asked, ProtoId<AlertPrototype> alert, TimeSpan time, bool queue = false)
    {
        var now = _timing.CurTime;
        var comp = EnsureComp<WGAskedComponent>(asked);
        if (!comp.Asks.TryGetValue(alert, out var asks))
            comp.Asks[alert] = asks = new List<WGPlayerAsk>();

        asks.RemoveAll(ask => now >= ask.Until + AskAgain || TerminatingOrDeleted(ask.Asker));
        if (asks.Any(ask => ask.Asker == asker || !queue && now < ask.Until))
            return false;

        asks.Add(new WGPlayerAsk(asker, now + time));
        RefreshAlert(asked, alert, asks);
        return true;
    }

    /// <summary>Answers yes to the oldest open question, as a click on its alert does.</summary>
    public bool TryAccept(Entity<WGAskedComponent?> asked, ProtoId<AlertPrototype> alert)
    {
        if (!Resolve(asked, ref asked.Comp, false) || !asked.Comp.Asks.TryGetValue(alert, out var asks)
            || !_blocker.CanConsciouslyPerformAction(asked))
            return false;

        var index = asks.FindIndex(ask => _timing.CurTime < ask.Until && !TerminatingOrDeleted(ask.Asker));
        if (index < 0)
            return false;

        var asker = asks[index].Asker;
        asks.RemoveAt(index);
        RefreshAlert(asked, alert, asks);

        var ev = new WGAskAcceptedEvent(asked, alert);
        RaiseLocalEvent(asker, ref ev);
        return true;
    }

    /// <summary>Takes back a question that has no answer yet. False if there is none.</summary>
    public bool TryWithdraw(EntityUid asker, Entity<WGAskedComponent?> asked, ProtoId<AlertPrototype> alert)
    {
        if (!Resolve(asked, ref asked.Comp, false) || !asked.Comp.Asks.TryGetValue(alert, out var asks))
            return false;

        var now = _timing.CurTime;
        var index = asks.FindIndex(ask => ask.Asker == asker && now < ask.Until);
        if (index < 0)
            return false;

        asks[index] = new WGPlayerAsk(asker, now);
        RefreshAlert(asked, alert, asks);
        return true;
    }

    /// <summary>Shows the alert for as long as any question behind it is open.</summary>
    private void RefreshAlert(EntityUid asked, ProtoId<AlertPrototype> alert, List<WGPlayerAsk> asks)
    {
        var now = _timing.CurTime;
        var until = asks.Select(ask => ask.Until).Append(now).Max();
        if (until > now)
            _alerts.ShowAlert(asked, alert, cooldown: (now, until), autoRemove: true);
        else
            _alerts.ClearAlert(asked, alert);
    }

    private void OnAlertClicked(Entity<WGAskedComponent> ent, ref WGAskAlertEvent args)
    {
        if (!args.Handled)
            args.Handled = TryAccept(ent.AsNullable(), args.AlertId);
    }
}
