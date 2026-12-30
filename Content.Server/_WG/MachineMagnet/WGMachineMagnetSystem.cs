using Content.Server.Power.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.MachineMagnet;

/// <summary>
/// Runs <see cref="WGMachineMagnetComponent"/> by the material silo magnet's rules: a toggle on the machine, one scan a
/// second and up to 15 items a scan, all lying on the ground outside any container, with the silo's popup for each. It does
/// nothing without power.
/// </summary>
public sealed partial class WGMachineMagnetSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private const int MaxItems = 15;
    private const int WalkTicks = 3;
    private static readonly TimeSpan ScanDelay = TimeSpan.FromSeconds(1);

    // A big pile the machine takes nothing from is looked at less often, as with the bag magnets.
    private const int PileSize = 64;
    private static readonly TimeSpan PileDelay = TimeSpan.FromSeconds(5);

    private readonly HashSet<EntityUid> _near = new();
    private EntityQuery<PhysicsComponent> _physicsQuery;

    public override void Initialize()
    {
        base.Initialize();
        _physicsQuery = GetEntityQuery<PhysicsComponent>();
        SubscribeLocalEvent<WGMachineMagnetComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGMachineMagnetComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
    }

    /// <summary>Switches a machine's magnet on or off, if it has one.</summary>
    public void SetEnabled(Entity<WGMachineMagnetComponent?> ent, bool enabled)
    {
        if (Resolve(ent, ref ent.Comp, false))
            ent.Comp.Enabled = enabled;
    }

    private void OnExamined(Entity<WGMachineMagnetComponent> ent, ref ExaminedEvent args)
    {
        var state = Loc.GetString(ent.Comp.Enabled
            ? "magnet-pickup-component-magnet-on"
            : "magnet-pickup-component-magnet-off");
        args.PushMarkup(Loc.GetString("magnet-pickup-component-on-examine-main", ("stateText", state)));
    }

    private void OnGetVerbs(Entity<WGMachineMagnetComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !HasComp<HandsComponent>(args.User))
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Act = () => ent.Comp.Enabled = !ent.Comp.Enabled,
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/Spare/poweronoff.svg.192dpi.png")),
            Text = Loc.GetString("magnet-pickup-component-toggle-verb"),
            Priority = 3,
        });
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // The bag and silo magnets walk on the other two ticks.
        if (_timing.CurTick.Value % WalkTicks != 1)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGMachineMagnetComponent>();
        while (query.MoveNext(out var uid, out var magnet))
        {
            if (!magnet.Enabled || magnet.NextScan > now)
                continue;

            magnet.NextScan = now + ScanDelay;
            if (this.IsPowered(uid, EntityManager) && !Scan((uid, magnet)) && _near.Count >= PileSize)
                magnet.NextScan = now + PileDelay;
        }

        _near.Clear();
    }

    /// <summary>Offers the machine the loose items in range and returns whether it took any.</summary>
    private bool Scan(Entity<WGMachineMagnetComponent> ent)
    {
        _near.Clear();
        _lookup.GetEntitiesInRange(ent.Owner, ent.Comp.Range, _near, LookupFlags.Dynamic | LookupFlags.Sundries);

        var taken = 0;
        foreach (var item in _near)
        {
            if (!_physicsQuery.TryComp(item, out var physics) ||
                physics.BodyStatus != BodyStatus.OnGround ||
                _whitelist.IsWhitelistFail(ent.Comp.Whitelist, item))
                continue;

            var ev = new WGMachineMagnetPullEvent(item);
            RaiseLocalEvent(ent, ref ev);
            if (ev.Taken)
            {
                taken++;
                _popup.PopupEntity(Loc.GetString("machine-insert-item", ("user", ent.Owner), ("machine", ent.Owner), ("item", item)), ent);
            }

            if (ev.Full || taken >= MaxItems)
                break;
        }

        return taken > 0;
    }
}
