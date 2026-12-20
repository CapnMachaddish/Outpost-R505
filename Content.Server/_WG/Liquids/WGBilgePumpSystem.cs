using Content.Server.Power.Components;
using Content.Shared._WG.Liquids;
using Content.Shared.Examine;
using Robust.Shared.Timing;

namespace Content.Server._WG.Liquids;

/// <summary>An anchored electric pump that ejects floodwater from its compartment.</summary>
[RegisterComponent]
public sealed partial class WGBilgePumpComponent : Component
{
    /// <summary>Maximum units removed per second.</summary>
    [DataField] public int Rate = 500;

    internal bool Pumping;
}

/// <summary>Runs each installed pump once per second, including on sealed hulls whose flood front sleeps.</summary>
public sealed partial class WGBilgePumpSystem : EntitySystem
{
    [Dependency] private WGFloodSystem _flood = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBilgePumpComponent, ExaminedEvent>(OnExamined);
    }

    private void OnExamined(Entity<WGBilgePumpComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;
        var xf = Transform(ent);
        if (!xf.Anchored || xf.GridUid is not { } grid || !TryComp<ApcPowerReceiverComponent>(ent, out var power) || !power.Powered)
        {
            args.PushMarkup(Loc.GetString("wg-bilge-offline"));
            return;
        }

        var status = _flood.IntakeStatus(grid, xf.LocalPosition.Floored());
        if (status is not ("wg-bilge-blocked" or "wg-bilge-seabed"))
            args.PushMarkup(Loc.GetString(ent.Comp.Pumping ? "wg-bilge-running" : "wg-bilge-ready"));
        if (status != "wg-bilge-ready")
            args.PushMarkup(Loc.GetString(status));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_time.CurTime < _next)
            return;
        _next = _time.CurTime + TimeSpan.FromSeconds(1);
        Step();
    }

    /// <summary>Draw from the attached deck only. Pools and infinite sources have no flood inventory.</summary>
    public void Step()
    {
        var pumps = EntityQueryEnumerator<WGBilgePumpComponent, ApcPowerReceiverComponent, TransformComponent>();
        while (pumps.MoveNext(out var uid, out var pump, out var power, out var xform))
        {
            var pumping = power.Powered && xform.Anchored && xform.GridUid is { } grid && xform.ParentUid == grid &&
                           _flood.Drain(grid, xform.LocalPosition.Floored(), pump.Rate) > 0;
            if (pump.Pumping == pumping)
                continue;
            pump.Pumping = pumping;
            _appearance.SetData(uid, WGBilgeVisuals.Pumping, pumping);
        }
    }
}
