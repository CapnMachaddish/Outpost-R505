using System.Linq;
using Content.Shared._WG.Inspector;
using Content.Shared.Database;
using Robust.Shared.Player;

namespace Content.Server._WG.Inspector;

public sealed partial class WGInspectorSystem
{
    private readonly Dictionary<string, WGInspectorCard> _cards = new();

    /// <summary>The cards, by the name of their component.</summary>
    public IReadOnlyDictionary<string, WGInspectorCard> Cards => _cards;

    private void InitializeCards()
    {
        foreach (var type in _reflection.GetAllChildren<WGInspectorCard>())
        {
            var card = _factory.CreateInstance<WGInspectorCard>(type);
            if (_cards.TryGetValue(card.Component, out var other))
                Log.Error($"{type} and {other.GetType()} are both cards for {card.Component}.");

            _cards[card.Component] = card;
        }
    }

    private WGInspectorCardState? Card(EntityUid uid, string component)
    {
        if (!_cards.TryGetValue(component, out var card))
            return null;

        var state = new WGInspectorCardState { Component = component, Title = Loc.GetString(card.Title) };
        card.Fill(uid, state.Lines);
        return state;
    }

    private void OnCard(WGInspectorCardRequest request, EntitySessionEventArgs args)
    {
        Reply(args.SenderSession, request.Entity, null, TryCard(args.SenderSession, request));
    }

    /// <summary>Presses a button of a card.</summary>
    public WGInspectorOutcome TryCard(ICommonSession user, WGInspectorCardRequest request)
    {
        if (!TryBegin(user, request.Entity, out var found, out var refusal))
            return refusal;

        var uid = found.Value;
        if (request is not { Component: not null, Action: not null, Target: not null, Prototype: not null, Number: not null }
            || !Factory.TryGetRegistration(request.Component, out var registration)
            || !HasComp(uid, registration.Type)
            || !_cards.TryGetValue(registration.Name, out var card)
            || Card(uid, registration.Name) is not { } state)
            return Refuse("wg-inspector-refuse-path");

        // The card as it is now decides: what it no longer offers can't be pressed from an old window.
        var button = state.Lines
            .SelectMany(line => line.Buttons)
            .FirstOrDefault(entry => entry.Action == request.Action && entry.Target == request.Target);
        if (button == null)
            return Refuse("wg-inspector-refuse-changed");

        if (button.Off != null)
            return new WGInspectorOutcome(false, button.Off);

        if (button.Needs != 0 && !_admin.HasAdminFlag(user, button.Needs))
            return Refuse("wg-inspector-refuse-needs", ("flag", button.Needs.ToString()));

        var entity = ToPrettyString(uid);
        var outcome = card.Act(uid, request);
        if (!outcome.Ok)
            return new WGInspectorOutcome(false, outcome.Text);

        var what = $"{registration.Name}.{request.Action} {request.Target.Replace('\n', ' ')}".TrimEnd();
        _adminLog.Add(LogType.WGInspector, LogImpact.High,
            $"{user:actor} used {what:path} on {entity:target} from \"{outcome.Old:old}\" to \"{outcome.New:new}\"");

        var undo = outcome.Undo;
        Remember(user, uid, $"{state.Title}: {button.Label}", outcome.Old, outcome.New,
            undo == null ? null : undoer => UndoCard(undoer, uid, what, undo));
        return new WGInspectorOutcome(true, outcome.Text);
    }

    private WGInspectorOutcome UndoCard(ICommonSession user, EntityUid uid, string what, Func<bool> undo)
    {
        if (TerminatingOrDeleted(uid) || !undo())
            return Refuse("wg-inspector-refuse-undo-gone");

        _adminLog.Add(LogType.WGInspector, LogImpact.High, $"{user:actor} undid {what:path} on {ToPrettyString(uid):target}");
        return Done("wg-inspector-done-undo");
    }
}
