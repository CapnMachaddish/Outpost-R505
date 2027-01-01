using Content.Server._WG.Planets.Hop;
using Content.Server.Chat.Managers;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.TrenchWar;
using Content.Shared.GameTicking;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.TrenchWar;

/// <summary>
/// A shielded world lets ships in and nothing out: a hull on its orbit layer can't hop back or jump away. Before going
/// in, a hull is warned and stands off a while.
/// </summary>
public sealed partial class WGPlanetShieldSystem : EntitySystem
{
    /// <summary>How long a hull stands off after her crew is warned, before the order to go in is taken.</summary>
    public static readonly TimeSpan StandOff = TimeSpan.FromSeconds(20);

    /// <summary>How long a warning stays given: after it, the crew is warned again.</summary>
    public static readonly TimeSpan Heard = TimeSpan.FromMinutes(3);

    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;

    /// <summary>When each hull's crew was last warned.</summary>
    private Dictionary<EntityUid, TimeSpan> _warned = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPlanetHopAttemptEvent>(OnHopAttempt);
        SubscribeLocalEvent<ConsoleFTLAttemptEvent>(OnFtlAttempt);
        SubscribeLocalEvent<WGOrbitEntryAttemptEvent>(OnOrbitEntry);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _warned.Clear());
    }

    /// <summary>Whether a shield closes over the map an entity is on.</summary>
    public bool IsHeld(EntityUid uid, out WGPlanetShieldComponent? shield)
    {
        shield = null;
        return Transform(uid).MapUid is { } map && TryComp(map, out shield);
    }

    private void OnHopAttempt(ref WGPlanetHopAttemptEvent args)
    {
        if (args.Cancelled || !IsHeld(args.Uid, out var shield))
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString(shield!.Refusal);
    }

    private void OnFtlAttempt(ref ConsoleFTLAttemptEvent args)
    {
        if (args.Cancelled || !IsHeld(args.Uid, out var shield))
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString(shield!.Refusal);
    }

    /// <summary>
    /// The first order to take a hull under a shield warns everyone aboard and is refused; given again after the
    /// stand-off, it is taken.
    /// </summary>
    private void OnOrbitEntry(ref WGOrbitEntryAttemptEvent args)
    {
        if (args.Cancelled || !HasComp<WGPlanetShieldComponent>(args.Orbit))
            return;

        var now = _timing.CurTime;
        if (_warned.TryGetValue(args.Hull, out var at) && now < at + Heard)
        {
            if (now >= at + StandOff)
                return;

            args.Cancelled = true;
            args.Reason = Loc.GetString("wg-planet-shield-standoff-wait", ("seconds", (int) Math.Ceiling((at + StandOff - now).TotalSeconds)));
            return;
        }

        _warned[args.Hull] = now;
        Warn(args.Hull, Name(args.Planet));
        args.Cancelled = true;
        args.Reason = Loc.GetString("wg-planet-shield-standoff", ("seconds", (int) StandOff.TotalSeconds));
    }

    /// <summary>Tells everyone aboard a hull, and aboard anything docked to her, what she is about to do.</summary>
    private void Warn(EntityUid hull, string planet)
    {
        var group = new HashSet<EntityUid>();
        _shuttle.GetAllDockedShuttles(hull, group);
        group.Add(hull);
        var message = Loc.GetString("wg-planet-shield-warning", ("planet", planet), ("seconds", (int) StandOff.TotalSeconds));
        var aboard = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (aboard.MoveNext(out var uid, out var actor, out var xform))
        {
            if (xform.GridUid is not { } on || !group.Contains(on))
                continue;

            _popup.PopupEntity(message, uid, uid, PopupType.LargeCaution);
            _chat.DispatchServerMessage(actor.PlayerSession, message);
        }
    }
}
