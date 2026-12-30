using System.Linq;
using Content.Server.Body.Components;
using Content.Server.Forensics;
using Content.Shared._WG.RaceVulpkanin;
using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Content.Shared.Fluids.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceVulpkanin;

/// <summary>
/// The Take scent verb on any item, puddle or creature with blood, and the trail it shows for two minutes.
/// Only the tracker's own player is sent the trail, and only the part right around them.
/// </summary>
public sealed partial class WGScentTrackingSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private ForensicsSystem _forensics = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGNoseSystem _nose = default!;
    [Dependency] private WGScentTrailSystem _trails = default!;

    /// <summary>How far from the tracker a trail shows, in tiles.</summary>
    public const int SightRange = 4;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    /// <summary>How often an unchanged trail is sent again, short of the time a client keeps it for.</summary>
    private static readonly TimeSpan Resend = TimeSpan.FromSeconds(2);
    private const float ClientSeconds = 3f;

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/paw.svg.192dpi.png"));

    private readonly HashSet<EntityUid> _tracking = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGScentTrackerComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGScentTrackerComponent, WGTakeScentDoAfterEvent>(OnTaken);
        SubscribeLocalEvent<WGScentTrackerComponent, WGDropScentAlertEvent>(OnDropped);
        SubscribeLocalEvent<WGScentTrackerComponent, ComponentShutdown>(OnShutdown);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_tracking.Count == 0 || _timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        foreach (var uid in _tracking.ToArray())
        {
            if (!TryComp<WGScentTrackerComponent>(uid, out var tracker))
            {
                _tracking.Remove(uid);
                continue;
            }

            if (_timing.CurTime < tracker.Until)
            {
                SendTrail((uid, tracker));
                continue;
            }

            Drop((uid, tracker));
            _popup.PopupEntity(Loc.GetString("wg-scent-faded"), uid, uid);
        }
    }

    private void OnGetVerbs(Entity<WGScentTrackerComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User
            || !HoldsScent(args.Target) && !HasComp<PuddleComponent>(args.Target))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Act = () => StartTaking(ent, target),
            Text = Loc.GetString("wg-scent-verb"),
            Message = Loc.GetString("wg-scent-verb-message"),
            Icon = VerbIcon,
        });
    }

    /// <summary>
    /// Whether something is a thing people's scents get on: a creature with blood, or an item. The verb and soap go by
    /// this and not by whether there is a scent, which would tell a player's body or belongings from any other.
    /// </summary>
    public bool HoldsScent(EntityUid uid)
    {
        return IsCreature(uid) || HasComp<ItemComponent>(uid);
    }

    private bool IsCreature(EntityUid uid)
    {
        return HasComp<MobStateComponent>(uid) && HasComp<BloodstreamComponent>(uid);
    }

    /// <summary>Starts taking a scent. A person being smelled is told so.</summary>
    public bool StartTaking(Entity<WGScentTrackerComponent> ent, EntityUid target)
    {
        if (!_nose.CanSmell(ent))
            return false;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.TakeDelay, new WGTakeScentDoAfterEvent(), ent, target)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = false,
            }))
            return false;

        _nose.PlaySniff(ent);
        if (IsCreature(target))
            _popup.PopupEntity(Loc.GetString("wg-scent-sniffed", ("user", Identity.Entity(ent, EntityManager))), ent, target, PopupType.Medium);
        return true;
    }

    private void OnTaken(Entity<WGScentTrackerComponent> ent, ref WGTakeScentDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = true;
        if (!_nose.CanSmell(ent))
            return;

        if (ScentOf(ent, target) is not { } scent)
        {
            _popup.PopupEntity(Loc.GetString("wg-scent-none"), target, ent);
            return;
        }

        ent.Comp.Scent = scent;
        ent.Comp.Until = _timing.CurTime + ent.Comp.TrackFor;
        _tracking.Add(ent);
        _alerts.ShowAlert(ent, ent.Comp.Alert, cooldown: (_timing.CurTime, ent.Comp.Until));
        SendTrail(ent);
        _popup.PopupEntity(Loc.GetString(ent.Comp.Sent.Count > 0 ? "wg-scent-taken" : "wg-scent-taken-no-trail"), ent, ent);
    }

    private void OnDropped(Entity<WGScentTrackerComponent> ent, ref WGDropScentAlertEvent args)
    {
        if (args.Handled || ent.Comp.Scent == null)
            return;

        args.Handled = true;
        Drop(ent);
        _popup.PopupEntity(Loc.GetString("wg-scent-dropped"), ent, ent);
    }

    private void OnShutdown(Entity<WGScentTrackerComponent> ent, ref ComponentShutdown args)
    {
        _tracking.Remove(ent);
    }

    /// <summary>Whose scent is on something, as a number that names nobody, or null for none.</summary>
    public int? ScentOf(EntityUid tracker, EntityUid target)
    {
        if (IsCreature(target))
            return _trails.BodyScent(target);

        return HasComp<PuddleComponent>(target)
            ? _trails.BloodScent(target, _forensics.GetSolutionsDNA(target))
            : _trails.ItemScent(target, tracker);
    }

    private void Drop(Entity<WGScentTrackerComponent> ent)
    {
        ent.Comp.Scent = null;
        _tracking.Remove(ent);
        _alerts.ClearAlert(ent, ent.Comp.Alert);
        Send(ent, EntityUid.Invalid, new List<WGWisp>());
    }

    /// <summary>Sends the tracker's player the wisps around them, if they differ from the last ones or those are about to fade.</summary>
    private void SendTrail(Entity<WGScentTrackerComponent> ent)
    {
        var wisps = new List<WGWisp>();
        var xform = Transform(ent);
        var grid = xform.GridUid ?? EntityUid.Invalid;
        if (ent.Comp.Scent is { } scent && grid.IsValid() && xform.ParentUid == grid && _nose.CanSmell(ent, popup: false))
            _trails.GetWisps(scent, grid, xform.LocalPosition, SightRange, wisps);

        if (grid == ent.Comp.SentGrid && wisps.SequenceEqual(ent.Comp.Sent)
            && (wisps.Count == 0 || _timing.CurTime < ent.Comp.SentAt + Resend))
            return;

        Send(ent, grid, wisps);
    }

    private void Send(Entity<WGScentTrackerComponent> ent, EntityUid grid, List<WGWisp> wisps)
    {
        ent.Comp.Sent = wisps;
        ent.Comp.SentGrid = grid;
        ent.Comp.SentAt = _timing.CurTime;
        _nose.SendWisps(ent, WGWispKind.Trail, grid, wisps, ClientSeconds);
    }
}
