using System.Diagnostics.CodeAnalysis;
using Content.Server.Carrying;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.RaceOni.HoldDoor;
using Content.Shared._WG.RaceOni.ShoulderLoad;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;

namespace Content.Server._WG.RaceOni;

/// <summary>What an Oni needs for a feat of strength: a body that is up and free, two empty hands and some breath left.</summary>
public sealed partial class WGOniStrengthSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    /// <summary>How many seconds of strain someone needs in them to begin.</summary>
    private const float Reserve = 5f;

    /// <summary>
    /// Whether someone can begin a feat that spends <paramref name="drain"/> stamina a second. Hands that would be let
    /// go of first are named in <paramref name="freed"/>.
    /// </summary>
    public bool CanBegin(EntityUid uid, float drain, [NotNullWhen(false)] out string? reason, int freed = 0)
    {
        reason = null;
        if (!CanKeep(uid))
            reason = "wg-oni-refuse-out";
        else if (HasComp<WGShoulderingComponent>(uid) || HasComp<WGHoldingDoorComponent>(uid) || HasComp<CarryingComponent>(uid)
                 || HasComp<BeingCarriedComponent>(uid) || HasComp<WGShoulderRideComponent>(uid)
                 || TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled)
            reason = "wg-oni-refuse-busy";
        else if (!TryComp<HandsComponent>(uid, out var hands) || hands.CountFreeHands() + freed < 2)
            reason = "wg-oni-refuse-hands";
        else if (TryComp<StaminaComponent>(uid, out var stamina)
                 && (stamina.Critical || stamina.CritThreshold - stamina.StaminaDamage <= drain * Reserve))
            reason = "wg-oni-refuse-tired";

        return reason == null;
    }

    /// <summary>Whether someone is still up, awake and free to use their hands.</summary>
    public bool CanKeep(EntityUid uid)
    {
        return _mobState.IsAlive(uid) && !_standing.IsDown(uid) && _blocker.CanInteract(uid, null);
    }

    /// <summary>Spends stamina on a feat, stopping short of a collapse. Returns false when there is none left to spend.</summary>
    public bool Strain(EntityUid uid, float amount)
    {
        if (!TryComp<StaminaComponent>(uid, out var stamina))
            return true;

        if (stamina.Critical || stamina.StaminaDamage + amount >= stamina.CritThreshold)
            return false;

        _stamina.TakeStaminaDamage(uid, amount, stamina, visual: false, damageLimit: stamina.CritThreshold - 1f);
        return true;
    }
}
