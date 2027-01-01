using Content.Shared._Onyx.Body.Systems;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Body.Organ;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;

namespace Content.Server._WG.InnateOrgans;

/// <summary>Mends added organs and modules in surgery, and modules that are out of a body with a welder.</summary>
public sealed partial class OrganMendSystem : EntitySystem
{
    [Dependency] private OrganHealthSystem _health = default!;
    [Dependency] private OrganMendSurgerySystem _surgery = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tools = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSurgeryMendOrgansStepComponent, SurgeryStepEvent>(OnMend);
        SubscribeLocalEvent<WGWeldableModuleComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGWeldableModuleComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGWeldableModuleComponent, WGModuleWeldDoAfterEvent>(OnWelded);
    }

    private void OnMend(Entity<WGSurgeryMendOrgansStepComponent> ent, ref SurgeryStepEvent args)
    {
        foreach (var organ in _surgery.AddedOrgans(args.Part))
        {
            _health.ChangeHealth(organ, FixedPoint2.New(ent.Comp.Amount));
        }
    }

    private void OnExamined(Entity<WGWeldableModuleComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && TryComp<WolfmedOrganComponent>(ent, out var health))
            args.PushMarkup(Loc.GetString("wg-module-integrity", ("percent", Percent(health))));
    }

    private void OnInteractUsing(Entity<WGWeldableModuleComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled
            || CompOrNull<OrganComponent>(ent)?.Body != null
            || !TryComp<WolfmedOrganComponent>(ent, out var health)
            || !_tools.HasQuality(args.Used, "Welding"))
            return;

        if (health.Health >= health.MaxHealth)
        {
            _popup.PopupEntity(Loc.GetString("wg-module-weld-full"), ent, args.User);
            args.Handled = true;
            return;
        }

        args.Handled = _tools.UseTool(args.Used, args.User, ent, ent.Comp.WeldTime, new[] { "Welding" }, new WGModuleWeldDoAfterEvent(), fuel: 2f);
    }

    private void OnWelded(Entity<WGWeldableModuleComponent> ent, ref WGModuleWeldDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled
            || CompOrNull<OrganComponent>(ent)?.Body != null
            || !TryComp<WolfmedOrganComponent>(ent, out var health))
            return;

        args.Handled = true;
        _health.ChangeHealth((ent, health), FixedPoint2.New(ent.Comp.Repair));
        _popup.PopupEntity(Loc.GetString("wg-module-welded", ("module", ent.Owner), ("percent", Percent(health))), ent, args.User);
    }

    private static int Percent(WolfmedOrganComponent health) => (int) MathF.Round(health.Fraction * 100f);
}
