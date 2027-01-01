using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Shared._WG.Inspector;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Reflection;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.ViewVariables;

namespace Content.Server._WG.Inspector;

/// <summary>How a request went. A refusal without a text is one that isn't answered at all.</summary>
public readonly record struct WGInspectorOutcome(bool Ok, string Text)
{
    /// <summary>Whether the sender may be told anything.</summary>
    public bool Answer => Text.Length > 0;
}

/// <summary>
/// The server side of the Inspector, the staff window that shows and changes the components of any entity. The window
/// keeps nothing open here: each refresh and each change is a request of its own, and each one checks the sender's flags.
/// </summary>
public sealed partial class WGInspectorSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IDynamicTypeFactory _factory = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IReflectionManager _reflection = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private IViewVariablesManager _vvm = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedMindSystem _mind = default!;

    /// <summary>The longest name of a component, and the longest search, that is looked at.</summary>
    private const int MaxName = 200;

    /// <summary>How many values can be open at once.</summary>
    private const int MaxOpen = 300;

    /// <summary>How many changes are kept for each member of staff to take back.</summary>
    private const int MaxHistory = 100;

    /// <summary>The outcome for someone who may not even look: nothing is sent back.</summary>
    private static readonly WGInspectorOutcome Silent = new(false, string.Empty);

    private readonly Dictionary<NetUserId, List<Change>> _history = new();
    private WGInspectorFormat _format = default!;
    private int _nextChange;

    /// <summary>A change that was made, with what takes it back.</summary>
    private sealed class Change
    {
        public required int Id;
        public required EntityUid Entity;
        public required string Text;
        public required string Old;
        public required string New;

        /// <summary>Whether it reached many entities, so that it is listed on all of them and outlives this one.</summary>
        public bool Many;

        /// <summary>Takes the change back and says how it went; null if nothing can.</summary>
        public Func<ICommonSession, WGInspectorOutcome>? Undo;
    }

    public override void Initialize()
    {
        base.Initialize();
        _format = new WGInspectorFormat(EntityManager, _serialization);
        InitializeCards();
        InitializeHandlers();

        SubscribeNetworkEvent<WGInspectorViewRequest>(OnView);
        SubscribeNetworkEvent<WGInspectorChangeRequest>(OnChange);
        SubscribeNetworkEvent<WGInspectorUndoRequest>(OnUndo);
        SubscribeNetworkEvent<WGInspectorComponentRequest>(OnComponent);
        SubscribeNetworkEvent<WGInspectorAddableRequest>(OnAddable);
        SubscribeNetworkEvent<WGInspectorCardRequest>(OnCard);
        SubscribeNetworkEvent<WGInspectorManyRequest>(OnMany);
        SubscribeNetworkEvent<WGInspectorManyChangeRequest>(OnManyChange);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    public override void Shutdown()
    {
        ShutdownHandlers();
        base.Shutdown();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateJobs();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        // A change that is cut off is still logged with what it reached.
        foreach (var job in _jobs)
        {
            Finish(job, false);
        }

        _jobs.Clear();
        _history.Clear();
    }

    private void OnView(WGInspectorViewRequest request, EntitySessionEventArgs args)
    {
        if (View(args.SenderSession, request) is { } view)
            RaiseNetworkEvent(view, args.SenderSession);
    }

    private void OnChange(WGInspectorChangeRequest request, EntitySessionEventArgs args)
    {
        Reply(args.SenderSession, request.Entity, request.Path, TryChange(args.SenderSession, request));
    }

    private void OnUndo(WGInspectorUndoRequest request, EntitySessionEventArgs args)
    {
        Reply(args.SenderSession, request.Entity, null, TryUndo(args.SenderSession, request.Id, request.Entity));
    }

    private void OnComponent(WGInspectorComponentRequest request, EntitySessionEventArgs args)
    {
        Reply(args.SenderSession, request.Entity, null, TryChangeComponent(args.SenderSession, request));
    }

    private void OnAddable(WGInspectorAddableRequest request, EntitySessionEventArgs args)
    {
        if (!CanChange(args.SenderSession) || !TryFind(request.Entity, out var uid))
            return;

        RaiseNetworkEvent(new WGInspectorAddable { Entity = request.Entity, Components = Addable(uid.Value) }, args.SenderSession);
    }

    private void Reply(ICommonSession user, NetEntity entity, WGInspectorPath? path, WGInspectorOutcome outcome)
    {
        if (outcome.Answer)
            RaiseNetworkEvent(new WGInspectorResult { Entity = entity, Path = path, Ok = outcome.Ok, Text = outcome.Text }, user);
    }

    /// <summary>Whether someone may look at entities right now.</summary>
    public bool CanLook(ICommonSession user)
    {
        return _admin.GetAdminData(user) is { } data && WGInspectorPermissions.CanLook(data.Flags);
    }

    /// <summary>Whether someone may change entities right now.</summary>
    public bool CanChange(ICommonSession user)
    {
        return _admin.GetAdminData(user) is { } data && WGInspectorPermissions.CanChange(data.Flags);
    }

    private bool TryFind(NetEntity entity, [NotNullWhen(true)] out EntityUid? uid)
    {
        return TryGetEntity(entity, out uid) && !TerminatingOrDeleted(uid.Value);
    }

    /// <summary>
    /// The first check of every request that changes something: the sender's flag, then the entity. Someone without any
    /// right to look isn't answered.
    /// </summary>
    private bool TryBegin(ICommonSession user, NetEntity entity, [NotNullWhen(true)] out EntityUid? uid, out WGInspectorOutcome refusal)
    {
        uid = null;
        refusal = default;
        if (!CanChange(user))
        {
            refusal = CanLook(user) ? Refuse("wg-inspector-refuse-flag") : Silent;
            return false;
        }

        if (TryFind(entity, out uid))
            return true;

        refusal = Refuse("wg-inspector-refuse-gone");
        return false;
    }

    private WGInspectorOutcome Refuse(string message, params (string, object)[] arguments)
    {
        return new WGInspectorOutcome(false, Loc.GetString(message, arguments));
    }

    private WGInspectorOutcome Done(string message, params (string, object)[] arguments)
    {
        // A value at the end of a sentence can bring its own full stop.
        var text = Loc.GetString(message, arguments);
        if (text.EndsWith("..") && !text.EndsWith("..."))
            text = text[..^1];
        else if (text.EndsWith("...."))
            text = text[..^1];

        return new WGInspectorOutcome(true, text);
    }

    /// <summary>What was changed last, newest first, seen from one entity.</summary>
    private List<WGInspectorHistoryRow> History(ICommonSession user, EntityUid uid)
    {
        var rows = new List<WGInspectorHistoryRow>();
        if (!_history.TryGetValue(user.UserId, out var changes))
            return rows;

        for (var i = changes.Count - 1; i >= 0; i--)
        {
            var change = changes[i];
            if (change.Entity == uid || change.Many)
            {
                rows.Add(new WGInspectorHistoryRow
                {
                    Id = change.Id,
                    Text = change.Text,
                    Old = change.Old,
                    New = change.New,
                    CanUndo = change.Undo != null,
                });
            }
        }

        return rows;
    }

    private void Remember(ICommonSession user, EntityUid uid, string text, string old, string @new, Func<ICommonSession, WGInspectorOutcome>? undo, bool many = false)
    {
        if (!_history.TryGetValue(user.UserId, out var changes))
            _history[user.UserId] = changes = new List<Change>();

        if (changes.Count >= MaxHistory)
            changes.RemoveAt(0);

        changes.Add(new Change
        {
            Id = ++_nextChange,
            Entity = uid,
            Text = text,
            Old = Shorten(old),
            New = Shorten(@new),
            Undo = undo,
            Many = many,
        });
    }

    /// <summary>Takes back one change of the sender's own. It leaves the list only once it worked.</summary>
    public WGInspectorOutcome TryUndo(ICommonSession user, int id, NetEntity window = default)
    {
        if (!CanChange(user))
            return CanLook(user) ? Refuse("wg-inspector-refuse-flag") : Silent;

        if (!_history.TryGetValue(user.UserId, out var changes) || changes.Find(change => change.Id == id) is not { Undo: { } undo } found)
            return Refuse("wg-inspector-refuse-undo-unknown");

        var outcome = undo(user);
        if (!outcome.Ok)
            return outcome;

        changes.Remove(found);

        // One to many ends later, and tells the window it was undone from.
        if (window.IsValid() && _jobs.Find(job => job.User == user) is { } started)
            started.Window = window;

        return outcome;
    }

    /// <summary>The newest change someone made that can be taken back, or null.</summary>
    public int? LastChange(ICommonSession user)
    {
        return _history.TryGetValue(user.UserId, out var changes) ? changes.LastOrDefault(change => change.Undo != null)?.Id : null;
    }

    /// <summary>The components the entity doesn't have.</summary>
    private string[] Addable(EntityUid uid)
    {
        return Factory.GetAllRegistrations()
            .Where(registration => !IsFixed(registration.Type) && !HasComp(uid, registration.Type))
            .Select(registration => registration.Name)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Components an entity can't be without, or that only the server's own code may give out.</summary>
    private static bool IsFixed(Type component)
    {
        return component == typeof(TransformComponent) || component == typeof(MetaDataComponent) || component == typeof(ActorComponent);
    }

    /// <summary>Adds or removes a component.</summary>
    public WGInspectorOutcome TryChangeComponent(ICommonSession user, WGInspectorComponentRequest request)
    {
        if (!TryBegin(user, request.Entity, out var found, out var refusal))
            return refusal;

        var uid = found.Value;
        if (request.Component is null)
            return Refuse("wg-inspector-refuse-path");

        if (!Factory.TryGetRegistration(request.Component, out var registration))
            return Refuse("wg-inspector-refuse-component-unknown", ("component", Shorten(request.Component)));

        var name = registration.Name;
        if (IsFixed(registration.Type))
            return Refuse("wg-inspector-refuse-component-fixed", ("component", name));

        if (HasComp(uid, registration.Type) == request.Add)
            return Refuse(request.Add ? "wg-inspector-refuse-component-has" : "wg-inspector-refuse-component-missing", ("component", name));

        // Written first: removing a component can delete the entity it was on.
        var entity = ToPrettyString(uid);
        try
        {
            if (request.Add)
                AddComp(uid, NewComponent(uid, registration));
            else
                RemComp(uid, registration.Type);
        }
        catch (Exception e)
        {
            Log.Error($"{user} could not {(request.Add ? "add" : "remove")} {name} on {entity}: {e}");
            _adminLog.Add(LogType.WGInspector, LogImpact.High,
                $"{user:actor} tried to {(request.Add ? "add" : "remove"):action} component {name:component} on {entity:target} and it failed part way");
            return Refuse("wg-inspector-refuse-component-failed", ("component", name));
        }

        _adminLog.Add(LogType.WGInspector, LogImpact.High,
            $"{user:actor} {(request.Add ? "added" : "removed"):action} component {name:component} on {entity:target}");

        var add = request.Add;
        Remember(user, uid,
            Loc.GetString(add ? "wg-inspector-history-added" : "wg-inspector-history-removed", ("component", WGInspectorFormat.Words(name))),
            string.Empty,
            string.Empty,
            add ? undoer => UndoAdd(undoer, uid, registration) : null);

        return Done(add ? "wg-inspector-done-added" : "wg-inspector-done-removed", ("component", WGInspectorFormat.Words(name)));
    }

    /// <summary>A component to add: as the entity's prototype has it, or else with its defaults.</summary>
    private IComponent NewComponent(EntityUid uid, ComponentRegistration registration)
    {
        return MetaData(uid).EntityPrototype is { } prototype && prototype.Components.TryGetValue(registration.Name, out var entry)
            ? Factory.GetComponent(entry)
            : Factory.GetComponent(registration);
    }

    private WGInspectorOutcome UndoAdd(ICommonSession user, EntityUid uid, ComponentRegistration registration)
    {
        if (TerminatingOrDeleted(uid) || !RemComp(uid, registration.Type))
            return Refuse("wg-inspector-refuse-undo-gone");

        _adminLog.Add(LogType.WGInspector, LogImpact.High,
            $"{user:actor} undid adding component {registration.Name:component} on {ToPrettyString(uid):target}");
        return Done("wg-inspector-done-undo");
    }

    /// <summary>The user name of the player whose mind is in an entity.</summary>
    private string? PlayerOf(EntityUid uid)
    {
        return _mind.TryGetMind(uid, out _, out var mind) && mind.UserId is { } user && _players.TryGetPlayerData(user, out var data)
            ? data.UserName
            : null;
    }

    /// <summary>The paths of a request that can be used at all, up to a limit.</summary>
    private static IEnumerable<WGInspectorPath> Sane(List<WGInspectorPath>? paths, int max)
    {
        return (paths ?? new List<WGInspectorPath>()).Where(IsSane).Take(max);
    }

    /// <summary>Whether a path sent by a client has all its parts, at a length that can lead somewhere.</summary>
    private static bool IsSane(WGInspectorPath? path)
    {
        return path is { Component: { Length: > 0 and <= MaxName }, Steps: { Length: > 0 and <= MaxDepth } steps }
            && Array.TrueForAll(steps, step => step is { Length: > 0 and <= WGInspectorFormat.MaxText });
    }

    /// <summary>What the window shows of an entity, or null if the viewer may not look.</summary>
    public WGInspectorView? View(ICommonSession user, WGInspectorViewRequest request)
    {
        if (!CanLook(user))
            return null;

        var view = new WGInspectorView
        {
            Sequence = request.Sequence,
            Entity = request.Entity,
            CanChange = CanChange(user),
        };

        if (!TryFind(request.Entity, out var found))
        {
            view.Gone = true;
            return view;
        }

        var uid = found.Value;
        var prototype = MetaData(uid).EntityPrototype;
        view.Name = Name(uid);
        view.Prototype = prototype?.ID;
        view.Player = _admin.HasAdminFlag(user, AdminFlags.Admin) ? PlayerOf(uid) : null;
        view.Components = Components(uid, request);
        view.History = History(user, uid);
        view.Component = request.Component;
        if (request.Component != null && Factory.TryGetRegistration(request.Component, out var registration)
            && EntityManager.TryGetComponent(uid, registration, out var component))
        {
            AddRows(view.Rows, uid, registration, component, Sane(request.Open, MaxOpen), view.CanChange);
            view.Card = Card(uid, registration.Name);
        }

        foreach (var pin in Sane(request.Pins, MaxPins))
        {
            if (PinRow(uid, pin, view.CanChange) is { } row)
                view.Pins.Add(row);
        }

        return view;
    }
}
