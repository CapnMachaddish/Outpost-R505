using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.LimbTargeting;

namespace Content.Server._WG.LimbTargeting;

/// <summary>Lets players choose which of a zone's limbs they aim at.</summary>
public sealed class WGLimbTargetingSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGTargetLimbEvent>(OnTargetLimb);
    }

    private void OnTargetLimb(WGTargetLimbEvent message, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user
            || !TryComp(user, out TargetingComponent? targeting)
            || message.Limb > WGLimbTargeting.MaxLimb
            || !WGLimbTargeting.HasLimbs(targeting.Target))
            return;

        targeting.Limb = message.Limb;
        Dirty(user, targeting);
    }
}
