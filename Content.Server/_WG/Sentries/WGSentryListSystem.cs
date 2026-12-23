using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.NPC.Components;
using Content.Server.Popups;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.StatusIcon;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Sentries;

/// <summary>
/// Lets whoever set a sentry down choose who it spares afterwards: swiping an ID card adds or drops that card, and its menu
/// adds or drops a job. The sentry goes by the ID a person wears or holds, so a lost card opens it to whoever finds it.
/// </summary>
public sealed partial class WGSentryListSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedIdCardSystem _ids = default!;

    /// <summary>How often a sentry with a list reads the IDs round it.</summary>
    private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(1);

    /// <summary>How near, in metres, someone has to be for their job to be offered in the menu.</summary>
    private const float MenuRange = 10f;

    private readonly HashSet<Entity<MobStateComponent>> _near = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSentryListComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGSentryListComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGSentryListComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>Whether someone may change a sentry's list: they were beside it when it was set down.</summary>
    public bool MayEdit(EntityUid sentry, EntityUid user)
    {
        return TryComp<NPCImprintingOnSpawnBehaviourComponent>(sentry, out var imprint) && imprint.Friends.Contains(user);
    }

    private void OnInteractUsing(Entity<WGSentryListComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_ids.TryGetIdCard(args.Used, out var card))
            return;

        args.Handled = true;
        if (!MayEdit(ent, args.User))
        {
            _popup.PopupEntity(Loc.GetString("wg-sentry-list-denied"), ent, args.User);
            return;
        }

        var added = ToggleCard(ent, card);
        _popup.PopupEntity(Loc.GetString(added ? "wg-sentry-list-card-added" : "wg-sentry-list-card-removed", ("name", CardName(card))), ent, args.User);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(args.User):player} {(added ? "added" : "dropped")} {ToPrettyString(card)} {(added ? "to" : "from")} the list {ToPrettyString(ent)} spares");
    }

    private void OnGetVerbs(Entity<WGSentryListComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !MayEdit(ent, args.User))
            return;

        var user = args.User;
        var category = new VerbCategory(Loc.GetString("wg-sentry-list-jobs"), null);
        foreach (var (job, name) in JobsNear(ent).OrderBy(job => job.Name))
        {
            var listed = ent.Comp.Jobs.Contains(job);
            args.Verbs.Add(new AlternativeVerb
            {
                Category = category,
                Text = Loc.GetString(listed ? "wg-sentry-list-job-drop" : "wg-sentry-list-job-add", ("job", name)),
                Act = () =>
                {
                    ToggleJob(ent, job);
                    _adminLog.Add(LogType.Action, LogImpact.Low,
                        $"{ToPrettyString(user):player} {(listed ? "dropped" : "added")} the job {job} {(listed ? "from" : "to")} the list {ToPrettyString(ent)} spares");
                },
            });
        }

        if (ent.Comp.Cards.Count + ent.Comp.Jobs.Count == 0)
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-sentry-list-clear"),
            Act = () =>
            {
                ent.Comp.Cards.Clear();
                ent.Comp.Jobs.Clear();
                Read(ent);
            },
        });
    }

    private void OnExamined(Entity<WGSentryListComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        ent.Comp.Cards.RemoveWhere(card => TerminatingOrDeleted(card));
        var names = ent.Comp.Cards.Select(card => CardName(card)).Concat(ent.Comp.Jobs.Select(JobName)).ToList();
        args.PushMarkup(names.Count == 0
            ? Loc.GetString("wg-sentry-list-examine-empty")
            : Loc.GetString("wg-sentry-list-examine", ("names", Robust.Shared.Utility.FormattedMessage.EscapeText(string.Join(", ", names)))));
    }

    /// <summary>Adds an ID card to a sentry's list, or drops it if it is there. True if it was added.</summary>
    public bool ToggleCard(Entity<WGSentryListComponent> ent, EntityUid card)
    {
        var added = ent.Comp.Cards.Add(card);
        if (!added)
            ent.Comp.Cards.Remove(card);
        Read(ent);
        return added;
    }

    /// <summary>Adds a job to a sentry's list, or drops it if it is there. True if it was added.</summary>
    public bool ToggleJob(Entity<WGSentryListComponent> ent, ProtoId<JobIconPrototype> job)
    {
        var added = ent.Comp.Jobs.Add(job);
        if (!added)
            ent.Comp.Jobs.Remove(job);
        Read(ent);
        return added;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGSentryListComponent>();
        while (query.MoveNext(out var uid, out var list))
        {
            if (now < list.NextRead)
                continue;

            list.NextRead = now + ReadInterval;
            if (list.Cards.Count + list.Jobs.Count + list.Spared.Count > 0)
                Read((uid, list));
        }
    }

    /// <summary>Reads the IDs round a sentry: spares those on its list, and drops those no longer on it.</summary>
    private void Read(Entity<WGSentryListComponent> ent)
    {
        foreach (var spared in ent.Comp.Spared.ToList())
        {
            if (!TerminatingOrDeleted(spared) && Listed(ent, spared))
                continue;

            ent.Comp.Spared.Remove(spared);
            _factions.WgStopIgnoring(ent.Owner, spared);
        }

        if (ent.Comp.Cards.Count + ent.Comp.Jobs.Count == 0)
            return;

        _near.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.ReadRange, _near);
        foreach (var (mob, _) in _near)
        {
            // Those beside it when it was set down are spared whatever the list says.
            if (_factions.IsIgnored(ent.Owner, mob) || !Listed(ent, mob))
                continue;

            _factions.IgnoreEntity(ent.Owner, mob);
            ent.Comp.Spared.Add(mob);
        }
    }

    private bool Listed(Entity<WGSentryListComponent> ent, EntityUid mob)
    {
        return _ids.TryFindIdCard(mob, out var card) && (ent.Comp.Cards.Contains(card) || ent.Comp.Jobs.Contains(card.Comp.JobIcon));
    }

    /// <summary>The jobs the menu offers: those on the list, and those of the people near the sentry.</summary>
    private List<(ProtoId<JobIconPrototype> Id, string Name)> JobsNear(Entity<WGSentryListComponent> ent)
    {
        var jobs = new HashSet<ProtoId<JobIconPrototype>>(ent.Comp.Jobs);
        _near.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, MenuRange, _near);
        foreach (var (mob, _) in _near)
        {
            if (_ids.TryFindIdCard(mob, out var card))
                jobs.Add(card.Comp.JobIcon);
        }

        return jobs.Select(job => (job, JobName(job))).Where(job => job.Item2.Length > 0).ToList();
    }

    private string JobName(ProtoId<JobIconPrototype> job)
    {
        return _proto.TryIndex(job, out var icon) && icon.JobName.Length > 0 ? Loc.GetString(icon.JobName) : string.Empty;
    }

    private string CardName(EntityUid card)
    {
        return CompOrNull<IdCardComponent>(card)?.FullName is { Length: > 0 } name ? name : Name(card);
    }
}
