using Content.Server._WG.BloodChemistry;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;

namespace Content.Server._WG.RaceDiona;

/// <summary>Whether a Diona's body is free to do what a Diona does, and whether it stands in the light.</summary>
public sealed partial class WGDionaBodySystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGBloodChemistrySystem _chemistry = default!;

    /// <summary>The light that makes sap come back faster: the bottom of a shadekin's Low band, or a daylit sky.</summary>
    public const float BrightLight = 0.8f;

    /// <summary>Whether it is awake, uncuffed and on its feet, telling it why not.</summary>
    public bool CanAct(EntityUid uid)
    {
        if (Refusal(uid) is not { } refusal)
            return true;

        _popup.PopupEntity(Loc.GetString(refusal), uid, uid);
        return false;
    }

    /// <summary>Whether a body stands in bright light. Looks up the lights around it, so don't ask every tick.</summary>
    public bool InBrightLight(EntityUid uid)
    {
        return _chemistry.Lit(uid, BrightLight);
    }

    private string? Refusal(EntityUid uid)
    {
        if (!_mobState.IsAlive(uid) || HasComp<SleepingComponent>(uid))
            return "wg-diona-refuse-out";

        if (TryComp<CuffableComponent>(uid, out var cuffs) && !cuffs.CanStillInteract)
            return "wg-diona-refuse-cuffed";

        return _standing.IsDown(uid) || HasComp<KnockedDownComponent>(uid) || HasComp<StunnedComponent>(uid)
            ? "wg-diona-refuse-down"
            : null;
    }
}
