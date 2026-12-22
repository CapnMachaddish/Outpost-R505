using Content.Server._Mono.FireControl;
using Content.Server.Power.EntitySystems;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared.Examine;

namespace Content.Server._WG.CombatConsole;

/// <summary>Tells whoever examines a ship weapon when the gunnery server had no processing power left to link it.</summary>
public sealed partial class WGGunLinkExamineSystem : EntitySystem
{
    [Dependency] private FireControlSystem _fireControl = default!;
    [Dependency] private PowerReceiverSystem _power = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FireControllableComponent, ExaminedEvent>(OnExamined);
    }

    private void OnExamined(Entity<FireControllableComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        // The cost itself is on every ship weapon already, from SpaceArtillerySystem.
        var cost = _fireControl.GetProcessingPowerCost(ent, ent.Comp);
        if (Refused(ent, cost) is { } free)
            args.PushMarkup(Loc.GetString("wg-gun-link-refused", ("cost", cost), ("free", free)));
    }

    /// <summary>The server's free processing power, if that is what keeps this weapon from linking.</summary>
    public int? Refused(Entity<FireControllableComponent> ent, int cost)
    {
        // An unpowered weapon, or one off its hardpoint, never asks the server.
        var xform = Transform(ent);
        if (ent.Comp.ControllingServer != null || !xform.Anchored || !_power.IsPowered(ent.Owner)
            || TryComp<HardpointAnchorableOnlyComponent>(ent, out var mount) && mount.anchoredTo == null
            || !TryComp<FireControlGridComponent>(xform.GridUid, out var grid)
            || !TryComp<FireControlServerComponent>(grid.ControllingServer, out var server))
            return null;

        var free = Math.Max(0, _fireControl.GetRemainingProcessingPower(grid.ControllingServer.Value, server));
        return cost > free ? free : null;
    }
}
