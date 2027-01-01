using Content.Server._WG.HullBond;
using Content.Server.DeviceLinking.Systems;
using Content.Shared._WG.Drydock;
using Content.Shared.DeviceLinking;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Links a mobile drydock crane or console, once bolted down, to the only unlinked partner on its ship. Station berths
/// and anything already linked are left to the multitool.
/// </summary>
public sealed partial class WGDrydockAutoLinkSystem : EntitySystem
{
    [Dependency] private DeviceLinkSystem _links = default!;

    /// <summary>Bolted down and not looked at yet. A ship still loading reads its saved links first.</summary>
    private readonly HashSet<EntityUid> _bolted = new();
    private readonly List<EntityUid> _ready = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDrydockCraneComponent, AnchorStateChangedEvent>(OnCraneAnchored);
        SubscribeLocalEvent<WGDrydockConsoleComponent, AnchorStateChangedEvent>(OnConsoleAnchored);
    }

    private void OnCraneAnchored(Entity<WGDrydockCraneComponent> ent, ref AnchorStateChangedEvent args) => Queue(ent, args.Anchored);

    private void OnConsoleAnchored(Entity<WGDrydockConsoleComponent> ent, ref AnchorStateChangedEvent args) => Queue(ent, args.Anchored);

    private void Queue(EntityUid uid, bool anchored)
    {
        // Only the mobile pair is bonded to its hull.
        if (anchored && HasComp<WGHullBondComponent>(uid))
            _bolted.Add(uid);
    }

    public override void Update(float frameTime)
    {
        if (_bolted.Count == 0)
            return;

        _ready.Clear();
        foreach (var uid in _bolted)
        {
            // On a hull still loading, or in stasis, it waits.
            if (TerminatingOrDeleted(uid) || !Paused(uid))
                _ready.Add(uid);
        }

        foreach (var uid in _ready)
        {
            _bolted.Remove(uid);
            if (!TerminatingOrDeleted(uid))
                TryLink(uid);
        }
    }

    private void TryLink(EntityUid uid)
    {
        if (!Unlinked(uid, out var grid))
            return;

        var isCrane = HasComp<WGDrydockCraneComponent>(uid);
        EntityUid? partner = null;
        var query = EntityQueryEnumerator<WGHullBondComponent>();
        while (query.MoveNext(out var other, out _))
        {
            if (other == uid || (isCrane ? !HasComp<WGDrydockConsoleComponent>(other) : !HasComp<WGDrydockCraneComponent>(other))
                || !Unlinked(other, out var otherGrid) || otherGrid != grid)
                continue;

            if (partner != null)
                return;
            partner = other;
        }

        if (partner is not { } found)
            return;

        var (console, crane) = isCrane ? (found, uid) : (uid, found);
        _links.ToggleLink(null, console, crane, WGDrydockConsoleComponent.CranePort, WGDrydockConsoleComponent.CraneReceiverPort);
    }

    /// <summary>Whether a mobile crane or console is bolted to a ship and has no drydock link.</summary>
    private bool Unlinked(EntityUid uid, out EntityUid grid)
    {
        grid = default;
        var xform = Transform(uid);
        if (!xform.Anchored || xform.GridUid is not { } on)
            return false;

        grid = on;
        if (HasComp<WGDrydockConsoleComponent>(uid))
            return _links.GetLinkedSinks(uid, WGDrydockConsoleComponent.CranePort).Count == 0;

        if (!TryComp<DeviceLinkSinkComponent>(uid, out var sink))
            return false;

        foreach (var source in sink.LinkedSources)
        {
            if (HasComp<WGDrydockConsoleComponent>(source))
                return false;
        }
        return true;
    }
}
