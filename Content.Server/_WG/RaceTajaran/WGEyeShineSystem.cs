using Content.Shared._WG.RaceTajaran;
using Content.Shared._WG.Species;
using Content.Shared.Flash;
using Content.Shared.Overlays;
using Content.Shared.Popups;

namespace Content.Server._WG.RaceTajaran;

/// <summary>What a flash costs eyes whose night vision is on, and the color a character picked for them.</summary>
public sealed partial class WGEyeShineSystem : SharedWGEyeShineSystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEyeShineComponent, WGFlashDurationEvent>(OnFlashDuration);
        SubscribeLocalEvent<WGEyeShineComponent, AfterFlashedEvent>(OnFlashed);
        SubscribeLocalEvent<WGEyeShineTintComponent, ComponentStartup>(OnTint);
    }

    private void OnFlashDuration(Entity<WGEyeShineComponent> ent, ref WGFlashDurationEvent args)
    {
        if (FlashedForLonger(ent))
            args.Duration *= ent.Comp.FlashMultiplier;
    }

    private void OnFlashed(Entity<WGEyeShineComponent> ent, ref AfterFlashedEvent args)
    {
        // The event also reaches the one who used the flash.
        if (args.Target == ent.Owner && FlashedForLonger(ent))
            _popup.PopupEntity(Loc.GetString("wg-eye-shine-flashed"), ent, ent, PopupType.MediumCaution);
    }

    private bool FlashedForLonger(Entity<WGEyeShineComponent> ent)
    {
        return ent.Comp.FlashMultiplier > 1f && TryComp<NightVisionComponent>(ent, out var vision) && vision.Enabled;
    }

    private void OnTint(Entity<WGEyeShineTintComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<WGEyeShineComponent>(ent, out var eyes))
            return;

        eyes.Color = ent.Comp.Shine;
        Dirty(ent, eyes);

        if (!TryComp<NightVisionComponent>(ent, out var vision))
            return;

        vision.PhosphorColor = ent.Comp.Picture;
        Dirty(ent, vision);
    }
}