using System.Linq;
using Content.Shared._WG.Inspector;
using Content.Shared.Database;
using Robust.Shared.Player;

namespace Content.Server._WG.Inspector;

public sealed partial class WGInspectorSystem
{
    /// <summary>The most entities one change may reach.</summary>
    public const int MaxMany = 500;

    /// <summary>How many of them are written in one tick, over all changes that are running.</summary>
    private const int ManyPerTick = 20;

    /// <summary>How many entities one log entry names.</summary>
    private const int ManyPerLog = 25;

    private readonly List<Job> _jobs = new();

    /// <summary>What an entity had before a change to many, and what it was given.</summary>
    private sealed record ManyOld(EntityUid Uid, string Name, object? Value, string Old, string New);

    /// <summary>A change to many entities that is being written, or taken back, a few in each tick.</summary>
    private sealed class Job
    {
        public required ICommonSession User;
        public required EntityUid Anchor;
        public required string AnchorName;

        /// <summary>The entity whose window is told how it went.</summary>
        public required NetEntity Window;
        public required WGInspectorPath Path;
        public required string Text;
        public required bool Null;
        public required string Scope;
        public readonly Queue<EntityUid> Targets = new();

        /// <summary>Set for one that takes another back: what to write to each.</summary>
        public Queue<ManyOld>? Undo;

        public readonly List<ManyOld> Written = new();
        public int Unchanged;
        public int Failed;
        public string? FirstReason;
    }

    private void OnMany(WGInspectorManyRequest request, EntitySessionEventArgs args)
    {
        if (Many(args.SenderSession, request) is { } many)
            RaiseNetworkEvent(many, args.SenderSession);
        else if (CanLook(args.SenderSession))
            Reply(args.SenderSession, request.Entity, request.Path, Refuse("wg-inspector-refuse-many"));
    }

    private void OnManyChange(WGInspectorManyChangeRequest request, EntitySessionEventArgs args)
    {
        Reply(args.SenderSession, request.Entity, request.Path, TryChangeMany(args.SenderSession, request));
    }

    /// <summary>The entities a change to many would reach, or null if there can't be one.</summary>
    public WGInspectorMany? Many(ICommonSession user, WGInspectorManyRequest request)
    {
        if (!TryBegin(user, request.Entity, out var found, out _)
            || !TryResolve(found.Value, request.Path, out var target) || !IsForMany(target))
            return null;

        var many = new WGInspectorMany { Entity = request.Entity, Path = request.Path, Scope = request.Scope };
        foreach (var uid in InScope(found.Value, target.Registration.Type, request.Scope))
        {
            if (!TryResolve(uid, request.Path, out var other))
                continue;

            many.Total++;
            if (many.Rows.Count >= MaxMany)
                continue;

            many.Rows.Add(new WGInspectorManyRow { Entity = GetNetEntity(uid), Name = Name(uid), Value = Text(other.Last.Value) });
        }

        many.Rows.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return many;
    }

    /// <summary>Only a plain field: the third entry of one entity's list has nothing to do with the third of another's.</summary>
    private bool IsForMany(Target target)
    {
        return !target.InList
            && target.Last.Writable
            && CanRead(target.Last.Type)
            && (target.Last.Value == null || _format.TrySimple(target.Last.Value, out _));
    }

    private IEnumerable<EntityUid> InScope(EntityUid anchor, Type component, WGInspectorScope scope)
    {
        var transform = Transform(anchor);
        var grid = transform.GridUid;
        var prototype = MetaData(anchor).EntityPrototype?.ID;
        if (scope != WGInspectorScope.MapPrototype && grid == null || scope != WGInspectorScope.ShipComponent && prototype == null)
            yield break;

        foreach (var (uid, _) in EntityManager.GetAllComponents(component, true))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            if (scope != WGInspectorScope.ShipComponent && MetaData(uid).EntityPrototype?.ID != prototype)
                continue;

            var other = Transform(uid);
            if (scope == WGInspectorScope.MapPrototype ? other.MapID == transform.MapID : other.GridUid == grid)
                yield return uid;
        }
    }

    /// <summary>Starts writing one value to many entities. The value and every entity are checked first.</summary>
    public WGInspectorOutcome TryChangeMany(ICommonSession user, WGInspectorManyChangeRequest request)
    {
        if (!TryBegin(user, request.Entity, out var found, out var refusal))
            return refusal;

        if (_jobs.Exists(running => running.User == user))
            return Refuse("wg-inspector-refuse-busy");

        if (request.Text is null)
            return Refuse("wg-inspector-refuse-path");

        if (request.Targets is not { Count: > 0 and <= MaxMany })
            return Refuse("wg-inspector-refuse-many-count", ("max", MaxMany));

        var anchor = found.Value;
        if (!TryResolve(anchor, request.Path, out var target) || !IsForMany(target))
            return Refuse("wg-inspector-refuse-many");

        if (!TryParse(target.Last.Type, target.Last.Member, request.Text, request.Null, out _, out var reason))
            return new WGInspectorOutcome(false, reason);

        // Only what the list offers: anything else was never shown to the sender.
        var offered = InScope(anchor, target.Registration.Type, request.Scope).ToHashSet();
        var job = new Job
        {
            User = user,
            Anchor = anchor,
            AnchorName = $"{ToPrettyString(anchor)}",
            Window = request.Entity,
            Path = request.Path,
            Text = request.Text,
            Null = request.Null,
            Scope = request.Scope.ToString(),
        };
        foreach (var net in request.Targets.Distinct())
        {
            if (TryFind(net, out var uid) && offered.Contains(uid.Value))
                job.Targets.Enqueue(uid.Value);
        }

        if (job.Targets.Count == 0)
            return Refuse("wg-inspector-refuse-gone");

        _jobs.Add(job);
        return Done("wg-inspector-done-many-started", ("count", job.Targets.Count));
    }

    /// <summary>Whether a change to many is still being written.</summary>
    public bool IsBusy(ICommonSession user)
    {
        return _jobs.Exists(running => running.User == user);
    }

    private void UpdateJobs()
    {
        var left = ManyPerTick;
        while (left > 0 && _jobs.Count > 0)
        {
            var job = _jobs[0];

            // Checked in every tick: whoever loses the flag half way writes nothing more.
            var allowed = CanChange(job.User);
            while (allowed && left > 0 && Step(job))
            {
                left--;
            }

            if (allowed && (job.Undo?.Count ?? job.Targets.Count) > 0)
                return;

            _jobs.RemoveAt(0);
            Finish(job, allowed);
        }
    }

    /// <summary>Writes the next entity of a change; false if there is none left.</summary>
    private bool Step(Job job)
    {
        if (job.Undo != null)
        {
            if (!job.Undo.TryDequeue(out var old))
                return false;

            StepBack(job, old);
            return true;
        }

        if (!job.Targets.TryDequeue(out var uid))
            return false;

        if (TerminatingOrDeleted(uid) || !TryResolve(uid, job.Path, out var target) || !IsForMany(target))
        {
            job.Failed++;
            return true;
        }

        var value = target.Last.Value;
        if (!TrySet(target, job.Text, job.Null, out var written, out var oldText, out var newText, out var reason))
        {
            job.Failed++;
            job.FirstReason ??= reason;
        }
        else if (written)
        {
            job.Written.Add(new ManyOld(uid, $"{ToPrettyString(uid)}", value, oldText, newText));
        }
        else
        {
            job.Unchanged++;
        }

        return true;
    }

    private void StepBack(Job job, ManyOld old)
    {
        if (TerminatingOrDeleted(old.Uid) || !TryResolve(old.Uid, job.Path, out var target) || !IsForMany(target))
        {
            job.Failed++;
            return;
        }

        var current = Show(target.Last.Value);
        if (!TryWrite(target, old.Value, target.Last.Value, out var reason))
        {
            job.Failed++;
            job.FirstReason ??= reason;
            return;
        }

        job.Written.Add(new ManyOld(old.Uid, old.Name, null, current, old.Old));
    }

    /// <summary>Logs a change to many, keeps it as one step to take back and tells the sender.</summary>
    private void Finish(Job job, bool allowed)
    {
        var undo = job.Undo != null;
        var action = undo ? "undo" : "set";
        var count = job.Written.Count;
        var left = job.Undo?.Count ?? job.Targets.Count;
        var value = job.Null ? Loc.GetString("wg-inspector-none") : job.Text;
        _adminLog.Add(LogType.WGInspector, LogImpact.Extreme,
            $"{job.User:actor} changed {job.Path.ToString():path} of {count} entities at once ({action:action}, {job.Scope:scope} of {job.AnchorName:target}) to \"{value:new}\", {job.Failed} failed, {left} not reached");
        foreach (var part in job.Written.Chunk(ManyPerLog))
        {
            var entities = string.Join("; ", part.Select(entry => $"{entry.Name}: \"{entry.Old}\" to \"{entry.New}\""));
            _adminLog.Add(LogType.WGInspector, LogImpact.High, $"{job.User:actor} changed {job.Path.ToString():path} ({action:action}) of {entities:entities}");
        }

        if (!undo && count > 0)
        {
            var before = job.Written.Select(entry => entry.Old).Distinct().Take(2).ToArray();
            var written = job.Written;
            Remember(job.User, job.Anchor,
                Loc.GetString("wg-inspector-history-many", ("field", Label(job.Path)), ("count", count)),
                before.Length == 1 ? before[0] : Loc.GetString("wg-inspector-history-many-old"),
                value,
                undoer => UndoMany(undoer, job, written),
                true);
        }

        if (!allowed)
            return;

        var text = Loc.GetString(undo ? "wg-inspector-done-many-undo" : "wg-inspector-done-many",
            ("count", count), ("same", job.Unchanged), ("failed", job.Failed));
        if (job.FirstReason != null)
            text = $"{text} {job.FirstReason}";

        Reply(job.User, job.Window, null, new WGInspectorOutcome(job.Failed == 0, text));
    }

    private WGInspectorOutcome UndoMany(ICommonSession user, Job done, List<ManyOld> written)
    {
        if (_jobs.Exists(running => running.User == user))
            return Refuse("wg-inspector-refuse-busy");

        _jobs.Add(new Job
        {
            User = user,
            Anchor = done.Anchor,
            AnchorName = done.AnchorName,
            Window = done.Window,
            Path = done.Path,
            Text = Loc.GetString("wg-inspector-history-many-old"),
            Null = false,
            Scope = done.Scope,
            Undo = new Queue<ManyOld>(written),
        });
        return Done("wg-inspector-done-many-started", ("count", written.Count));
    }
}
