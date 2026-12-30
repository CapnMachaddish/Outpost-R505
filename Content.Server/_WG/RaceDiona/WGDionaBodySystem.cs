using System.Linq;
using Content.Server._WG.BloodChemistry;
using Content.Server.Body.Components;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Cuffs.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;

namespace Content.Server._WG.RaceDiona;

/// <summary>Whether a Diona's body is free to do what a Diona does, and whether it stands in the light.</summary>
public sealed partial class WGDionaBodySystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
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

    /// <summary>Uses sap up. Nothing runs out of the body, as it would from a wound.</summary>
    public void SpendSap(EntityUid uid, FixedPoint2 amount)
    {
        if (TryComp<BloodstreamComponent>(uid, out var blood) && _solutions.ResolveSolution(uid, blood.BloodSolutionName, ref blood.BloodSolution))
            _solutions.SplitSolution(blood.BloodSolution.Value, amount);
    }

    /// <summary>Whether it is awake, uncuffed and on its feet, without a word to it.</summary>
    public bool IsFree(EntityUid uid)
    {
        return Refusal(uid) == null;
    }

    /// <summary>Whether a body stands in bright light. Looks up the lights around it, so don't ask every tick.</summary>
    public bool InBrightLight(EntityUid uid)
    {
        return _chemistry.Lit(uid, BrightLight);
    }

    /// <summary>Puts what somebody hung on a nymph on the floor beside it. Do this before the nymph goes.</summary>
    public void DropGear(EntityUid nymph)
    {
        foreach (var item in _inventory.GetHandOrInventoryEntities(nymph).ToList())
        {
            _transform.DropNextTo(item, nymph);
        }
    }

    /// <summary>Gives a nymph, or what it is in, the colour of the Diona it comes from or of another nymph of theirs.</summary>
    public void Colour(EntityUid nymph, EntityUid from)
    {
        var bark = CompOrNull<WGNymphColourComponent>(from)?.Bark ?? CompOrNull<HumanoidAppearanceComponent>(from)?.SkinColor;
        if (bark == null)
            return;

        var comp = EnsureComp<WGNymphColourComponent>(nymph);
        comp.Bark = bark.Value;
        Dirty(nymph, comp);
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
