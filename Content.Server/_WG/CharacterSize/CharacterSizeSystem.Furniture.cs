using Content.Server.Resist;
using Content.Server.Storage.Components;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.RMCCore.Storage;
using Content.Shared.Humanoid;
using Content.Shared.Popups;
using Content.Shared.StepTrigger.Systems;

namespace Content.Server._WG.CharacterSize;

/// <summary>Reads the mass of the person stepping on the platform.</summary>
[RegisterComponent]
public sealed partial class WGWeighingScaleComponent : Component;

public sealed partial class CharacterSizeSystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    private void InitializeFurniture()
    {
        SubscribeLocalEvent<HumanoidAppearanceComponent, RMCInsertIntoEntityStorageAttemptEvent>(OnStore);
        SubscribeLocalEvent<WGWeighingScaleComponent, StepTriggerAttemptEvent>(OnStepAttempt);
        SubscribeLocalEvent<WGWeighingScaleComponent, StepTriggeredOnEvent>(OnWeigh);
    }

    private void OnStore(Entity<HumanoidAppearanceComponent> ent, ref RMCInsertIntoEntityStorageAttemptEvent args)
    {
        if (_setDown == (ent.Owner, _timing.CurTick))
        {
            args.Cancelled = true;
            return;
        }

        // The dead go in whatever their size.
        if (args.Cancelled || _mobs.IsDead(ent) || !_cfg.GetCVar(CharacterSizeCVars.Clearance)
            || !HasComp<ResistLockerComponent>(args.Container)
            || !TryComp<EntityStorageComponent>(args.Container, out var storage))
            return;

        var roomy = HasComp<WGReinforcedFurnitureComponent>(args.Container);
        var size = _shape.Metrics(ent);
        if (!roomy && (size.NeedsRoomyLocker || size.TooTallForLocker && _sizes.IndoorPenalty(ent) > 0f))
        {
            args.Cancelled = true;
            _popup.PopupEntity(Loc.GetString("wg-size-too-large"), args.Container);
            return;
        }

        var units = size.StorageUnits;
        foreach (var other in storage.Contents.ContainedEntities)
        {
            if (other != ent.Owner && HasComp<HumanoidAppearanceComponent>(other))
                units += _shape.Metrics(other).StorageUnits;
        }

        if (units > (roomy ? 8 : 4))
            args.Cancelled = true;
    }

    private void OnStepAttempt(Entity<WGWeighingScaleComponent> ent, ref StepTriggerAttemptEvent args)
    {
        args.Continue = HasComp<HumanoidAppearanceComponent>(args.Tripper);
    }

    private void OnWeigh(Entity<WGWeighingScaleComponent> ent, ref StepTriggeredOnEvent args)
    {
        _popup.PopupEntity(_shape.Measurements(args.Tripper), ent, args.Tripper);
    }
}
