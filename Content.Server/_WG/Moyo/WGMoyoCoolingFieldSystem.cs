using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.EnergyShield;
using Content.Shared._WG.Gags;
using Content.Shared._WG.Moyo;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Popups;
using Content.Shared.Temperature;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// Runs worn cooling fields (<see cref="WGMoyoCoolingFieldComponent"/>): it refuses one that would form inside a
/// sealed suit or beside an energy shield, holds off incoming heat and cools the wearer while one runs, and lights it in
/// the item's field colour.
/// </summary>
public sealed partial class WGMoyoCoolingFieldSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private WolfmedBodyTemperatureSystem _bodyTemperature = default!;

    private const string SuitSlot = "outerClothing";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoCoolingFieldComponent, ItemToggleActivateAttemptEvent>(OnActivateAttempt);
        SubscribeLocalEvent<WGMoyoCoolingFieldComponent, ItemToggledEvent>(OnToggled);
        SubscribeLocalEvent<WGMoyoCoolingFieldComponent, InventoryRelayedEvent<ModifyChangedTemperatureEvent>>(OnModifyTemperature);
        SubscribeLocalEvent<WGMoyoCoolingFieldWearerComponent, ExaminedEvent>(OnExamined);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGMoyoCoolingFieldComponent, ItemToggleComponent>();
        while (query.MoveNext(out var uid, out var field, out var toggle))
        {
            if (!toggle.Activated || now < field.NextUpdate)
                continue;

            field.NextUpdate = now + field.Interval;
            Step((uid, field));
        }
    }

    /// <summary>The body a field is worn on, in a neck slot.</summary>
    public bool TryGetWearer(EntityUid field, out EntityUid wearer)
    {
        wearer = default;
        if (!_inventory.InSlotWithFlags(field, SlotFlags.NECK) ||
            !_inventory.TryGetContainingEntity(field, out var holder))
            return false;

        wearer = holder.Value;
        return true;
    }

    /// <summary>Why a field can't run on this body now, as a locale id, or null when it can.</summary>
    private string? Refusal(EntityUid wearer)
    {
        if (_inventory.TryGetSlotEntity(wearer, SuitSlot, out var suit) && HasComp<PressureProtectionComponent>(suit))
            return "wg-moyo-cooling-field-sealed";

        if (HasComp<WGEnergyShieldWearerComponent>(wearer))
            return "wg-moyo-cooling-field-shield";

        return null;
    }

    private void OnActivateAttempt(Entity<WGMoyoCoolingFieldComponent> ent, ref ItemToggleActivateAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (!TryGetWearer(ent, out var wearer))
        {
            args.Cancelled = true;
            args.Popup = Loc.GetString("wg-moyo-cooling-field-not-worn");
            return;
        }

        if (Refusal(wearer) is { } refusal)
        {
            args.Cancelled = true;
            args.Popup = Loc.GetString(refusal);
        }
    }

    private void OnToggled(Entity<WGMoyoCoolingFieldComponent> ent, ref ItemToggledEvent args)
    {
        _light.SetEnabled(ent, args.Activated);
        if (args.Activated && FieldColor(ent) is { } color)
            _light.SetColor(ent, color);

        ent.Comp.Budget = 0f;
        ent.Comp.NextUpdate = _timing.CurTime;
        if (args.Activated && TryGetWearer(ent, out var wearer))
        {
            EnsureComp<WGMoyoCoolingFieldWearerComponent>(wearer).Field = ent;
            return;
        }

        // Switched off, or dropped while on: whoever it was around moves to another field they still run, or leaves.
        var bodies = EntityQueryEnumerator<WGMoyoCoolingFieldWearerComponent>();
        while (bodies.MoveNext(out var body, out var around))
        {
            if (around.Field != ent.Owner)
                continue;

            if (OtherRunningField(body, ent) is { } other)
                around.Field = other;
            else
                RemCompDeferred<WGMoyoCoolingFieldWearerComponent>(body);
        }
    }

    /// <summary>A field other than this one running on the body's neck, if any.</summary>
    private EntityUid? OtherRunningField(EntityUid body, EntityUid except)
    {
        var slots = _inventory.GetSlotEnumerator(body, SlotFlags.NECK);
        while (slots.NextItem(out var item))
        {
            if (item != except && HasComp<WGMoyoCoolingFieldComponent>(item) &&
                TryComp(item, out ItemToggleComponent? toggle) && toggle.Activated)
                return item;
        }

        return null;
    }

    /// <summary>The field's colour, from the item's own colours.</summary>
    public Color? FieldColor(Entity<WGMoyoCoolingFieldComponent> ent)
    {
        return TryComp<WGGagsComponent>(ent, out var gags) && ent.Comp.ColorSlot < gags.Colors.Count
            ? gags.Colors[ent.Comp.ColorSlot]
            : null;
    }

    /// <summary>One step of a running field: it stops off its wearer or refills its cap and cools the body.</summary>
    private void Step(Entity<WGMoyoCoolingFieldComponent> ent)
    {
        if (!TryGetWearer(ent, out var wearer))
        {
            _toggle.TryDeactivate(ent.Owner, predicted: false);
            return;
        }

        if (Refusal(wearer) is { } refusal)
        {
            _toggle.TryDeactivate(ent.Owner, predicted: false);
            _popup.PopupEntity(Loc.GetString(refusal + "-collapse"), wearer, wearer, PopupType.MediumCaution);
            return;
        }

        var seconds = (float) ent.Comp.Interval.TotalSeconds;
        ent.Comp.Budget = ent.Comp.BlockWatts * seconds;
        Cool(ent, wearer, seconds);
    }

    /// <summary>Takes out the heat the wearer has over the cooling line, and pulls an overheated core down after it.</summary>
    private void Cool(Entity<WGMoyoCoolingFieldComponent> ent, EntityUid wearer, float seconds)
    {
        if (!TryComp(wearer, out TemperatureComponent? temperature) ||
            !TryComp(wearer, out ThermalRegulatorComponent? regulator))
            return;

        var line = regulator.NormalBodyTemperature + ent.Comp.CoolAbove;
        var excess = (temperature.CurrentTemperature - line) * _temperature.GetHeatCapacity(wearer, temperature);
        var shed = MathF.Min(excess, ent.Comp.CoolingWatts * seconds);
        if (shed > 0f)
            _temperature.ChangeHeat(wearer, -shed, ignoreHeatResistance: true, temperature);

        if (_bodyTemperature.GetCore(wearer) is { } core && core > line)
            _bodyTemperature.CoolCore(wearer, seconds, ent.Comp.CoreCoolSeconds);
    }

    /// <summary>Holds off incoming heat while the field runs, down to its share, until the step's cap is spent.</summary>
    private void OnModifyTemperature(Entity<WGMoyoCoolingFieldComponent> ent,
        ref InventoryRelayedEvent<ModifyChangedTemperatureEvent> args)
    {
        var change = args.Args;
        if (change.TemperatureDelta <= 0f || ent.Comp.Budget <= 0f ||
            !TryComp(ent, out ItemToggleComponent? toggle) || !toggle.Activated)
            return;

        var held = MathF.Min(change.TemperatureDelta * (1f - ent.Comp.PassShare), ent.Comp.Budget);
        change.TemperatureDelta -= held;
        ent.Comp.Budget -= held;
    }

    private void OnExamined(Entity<WGMoyoCoolingFieldWearerComponent> ent, ref ExaminedEvent args)
    {
        // A field deleted while it ran leaves nothing to show, unless another still runs.
        if (!TryComp(ent.Comp.Field, out ItemToggleComponent? toggle) || !toggle.Activated ||
            !TryGetWearer(ent.Comp.Field, out var wearer) || wearer != ent.Owner)
        {
            if (OtherRunningField(ent, ent.Comp.Field) is not { } other)
            {
                RemCompDeferred<WGMoyoCoolingFieldWearerComponent>(ent);
                return;
            }

            ent.Comp.Field = other;
        }

        args.PushMarkup(Loc.GetString("wg-moyo-cooling-field-examine",
            ("target", Identity.Entity(ent, EntityManager))));
    }
}
