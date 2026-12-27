using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Inspector;
using Content.Shared.Power.Components;

namespace Content.Server._WG.Inspector.Cards;

/// <summary>A battery's charge, through the battery system.</summary>
public sealed partial class WGInspectorBatteryCard : WGInspectorCard
{
    public override string Component => "Battery";
    public override string Title => "wg-inspector-card-battery";

    public override void Fill(EntityUid uid, List<WGInspectorCardLine> lines)
    {
        if (!Entities.TryGetComponent<BatteryComponent>(uid, out var battery))
            return;

        var set = Button("set", string.Empty, "wg-inspector-card-battery-set", "check");
        set.Input = WGInspectorInput.Number;
        set.Number = Number(battery.CurrentCharge);
        lines.Add(new WGInspectorCardLine
        {
            Text = Loc.GetString("wg-inspector-card-battery-charge",
                ("charge", Shown(battery.CurrentCharge)),
                ("max", Shown(battery.MaxCharge)),
                ("percent", battery.MaxCharge > 0 ? Shown(battery.CurrentCharge / battery.MaxCharge * 100) : "0")),
            Buttons =
            {
                Button("recharge", string.Empty, "wg-inspector-card-battery-recharge", "battery-full"),
                Button("drain", string.Empty, "wg-inspector-card-battery-drain", "battery-empty"),
                set,
            },
        });
    }

    public override WGInspectorCardOutcome Act(EntityUid uid, WGInspectorCardRequest request)
    {
        if (!Entities.TryGetComponent<BatteryComponent>(uid, out var battery))
            return Refuse("wg-inspector-refuse-gone");

        float charge;
        switch (request.Action)
        {
            case "recharge":
                charge = battery.MaxCharge;
                break;
            case "drain":
                charge = 0;
                break;
            default:
                if (!TryNumber(request.Number, out charge) || charge < 0 || charge > battery.MaxCharge)
                    return Refuse("wg-inspector-refuse-between", ("min", "0"), ("max", Shown(battery.MaxCharge)));

                break;
        }

        var old = battery.CurrentCharge;
        var batteries = Sys<BatterySystem>();
        batteries.SetCharge(uid, charge, battery);
        return new WGInspectorCardOutcome(
            true,
            Loc.GetString("wg-inspector-card-battery-done", ("charge", Shown(battery.CurrentCharge))),
            Shown(old),
            Shown(battery.CurrentCharge),
            () =>
            {
                if (!Entities.TryGetComponent<BatteryComponent>(uid, out var current))
                    return false;

                batteries.SetCharge(uid, old, current);
                return true;
            });
    }
}
