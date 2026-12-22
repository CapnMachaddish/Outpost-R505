using Content.Shared.Body.Systems;
using Content.Shared.Mobs;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._Shitmed.Targeting.Events;
using Content.Shared.Body.Part;

namespace Content.Server._Shitmed.Targeting;
public sealed partial class TargetingSystem : SharedTargetingSystem
{
    [Dependency] private SharedBodySystem _bodySystem = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<TargetChangeEvent>(OnTargetChange);
        SubscribeLocalEvent<TargetingComponent, MobStateChangedEvent>(OnMobStateChange);
    }

    private void OnTargetChange(TargetChangeEvent message, EntitySessionEventArgs args)
    {
        // WOLFGATE(LimbTargeting) START: the message names the body, so any client could change where another player aims
        // if (!TryComp<TargetingComponent>(GetEntity(message.Uid), out var target))
        if (args.SenderSession.AttachedEntity is not { } user
            || GetEntity(message.Uid) != user
            || !TryComp<TargetingComponent>(user, out var target))
            return;
        // WOLFGATE END

        target.Target = message.BodyPart;
        target.Limb = 0; // WOLFGATE(LimbTargeting): a zone picked anew is any of its limbs
        Dirty(user, target);
    }

    private void OnMobStateChange(EntityUid uid, TargetingComponent component, MobStateChangedEvent args)
    {
        // Revival is handled by the server, so we're keeping all of this here.
        var changed = false;

        if (args.NewMobState == MobState.Dead)
        {
            foreach (var part in GetValidParts())
            {
                component.BodyStatus[part] = TargetIntegrity.Dead;
                changed = true;
            }
            // I love groin shitcode.
            component.BodyStatus[TargetBodyPart.Groin] = TargetIntegrity.Dead;
        }
        else if (args.OldMobState == MobState.Dead && (args.NewMobState == MobState.Alive || args.NewMobState == MobState.Critical))
        {
            component.BodyStatus = _bodySystem.GetBodyPartStatus(uid);
            changed = true;
        }

        if (changed)
        {
            Dirty(uid, component);
            RaiseNetworkEvent(new TargetIntegrityChangeEvent(GetNetEntity(uid)), uid);
        }
    }
}
