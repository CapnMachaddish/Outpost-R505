using Content.Server._WG.RaceOni.OneArm;
using Content.Shared._WG.RaceOni.OneArm;

namespace Content.Server.Carrying;

public sealed partial class CarryingSystem
{
    /// <summary>Starts to pick someone up on one arm. Everything else about the carry is the usual one.</summary>
    public bool WgStartOneArm(EntityUid carrier, EntityUid patient)
    {
        if (!TryComp<CarriableComponent>(patient, out var carriable) || carriable.CancelToken != null || HasComp<BeingCarriedComponent>(patient))
            return false;

        var arm = EnsureComp<WGOnOneArmComponent>(patient);
        arm.Carrier = carrier;
        arm.Lifted = false;
        if (CanCarry(carrier, patient, carriable))
        {
            StartCarryDoAfter(carrier, patient, carriable);
            if (carriable.CancelToken != null)
                return true;
        }

        RemComp<WGOnOneArmComponent>(patient);
        return false;
    }

    /// <summary>Whether this carrier would carry this person in both arms unless they chose not to.</summary>
    public bool WgNeedsBothArms(EntityUid carrier, EntityUid patient)
    {
        return HandsToCarry(carrier, patient) > 1;
    }

    /// <summary>Whether the carrier chose to use one arm for this person, now or while picking them up.</summary>
    private bool WgOnOneArm(EntityUid carrier, EntityUid patient)
    {
        return TryComp<WGOnOneArmComponent>(patient, out var arm) && arm.Carrier == carrier
               && (!arm.Lifted || HasComp<BeingCarriedComponent>(patient));
    }

    /// <summary>What carrying on one arm by choice multiplies the carrier's speed by.</summary>
    private float WgOneArmSpeed(EntityUid carrier, EntityUid patient)
    {
        return WgOnOneArm(carrier, patient) && TryComp<WGOneArmCarrierComponent>(carrier, out var strong) ? strong.Speed : 1f;
    }
}
