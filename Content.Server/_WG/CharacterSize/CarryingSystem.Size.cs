using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Hands;
using Content.Shared.Interaction;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Server.Carrying;

/// <summary>A volunteer supporting a patient for a second rescuer.</summary>
[RegisterComponent]
public sealed partial class WGCarryAssistComponent : Component
{
    /// <summary>The helper must keep both hands free and stay beside the lift.</summary>
    public EntityUid Helper;

    /// <summary>An unused offer expires after a short window.</summary>
    public TimeSpan Until;
}

public sealed partial class CarryingSystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _clock = default!;
    [Dependency] private ModSuitSystem _suits = default!;

    private void OfferAssistance(EntityUid uid, BodyRigShapeComponent shape, GetVerbsEvent<AlternativeVerb> args)
    {
        if (!_config.GetCVar(CharacterSizeCVars.Handling) || !args.CanAccess || !args.CanInteract
            || shape.Metrics.Category < SizeCategory.Large || !_standingState.IsDown(uid)
            || !CanHelp(args.User, uid))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-size-assist"),
            Act = () =>
            {
                if (!CanHelp(user, uid) || HasComp<BeingCarriedComponent>(uid))
                    return;

                var offer = EnsureComp<WGCarryAssistComponent>(uid);
                offer.Helper = user;
                offer.Until = _clock.CurTime + TimeSpan.FromSeconds(15);
                _popupSystem.PopupEntity(Loc.GetString("wg-size-assisting"), uid, user);
            },
        });
    }

    private bool CanHelp(EntityUid helper, EntityUid patient)
    {
        return helper != patient && Exists(helper) && _mobStateSystem.IsAlive(helper)
            && !_standingState.IsDown(helper) && _actionBlockerSystem.CanInteract(helper, patient)
            && !HasComp<CarryingComponent>(helper) && !HasComp<BeingCarriedComponent>(helper)
            && TryComp<HandsComponent>(helper, out var hands) && hands.CountFreeHands() >= 2
            && _interaction.InRangeUnobstructed(helper, patient, 1.8f);
    }

    /// <summary>Check capacity at the start and end of pickup, including a willing second rescuer.</summary>
    private bool CanLift(EntityUid carrier, EntityUid patient, PhysicsComponent? actor = null, PhysicsComponent? body = null)
    {
        if (!Resolve(carrier, ref actor, false) || !Resolve(patient, ref body, false))
            return false;

        var capacity = actor.Mass * 2f;
        if (body.Mass <= capacity)
            return true;

        if (!_config.GetCVar(CharacterSizeCVars.Handling))
            return false;

        if (_suits.SupportsLoad(carrier))
            capacity *= 1.5f;

        if (Helper(carrier, patient) is { } helper && TryComp<PhysicsComponent>(helper, out var supporter))
            capacity += 2f * supporter.Mass;

        return body.Mass <= capacity;
    }

    /// <summary>Hands a carrier needs for a patient: one, under the handling setting, when it has 1.75 times their mass.</summary>
    private int HandsToCarry(EntityUid carrier, EntityUid patient, CarriableComponent? carriable = null)
    {
        var required = Resolve(patient, ref carriable, false) ? carriable.FreeHandsRequired : 2;
        if (!_config.GetCVar(CharacterSizeCVars.Handling)
            || !TryComp<PhysicsComponent>(carrier, out var actor) || !TryComp<PhysicsComponent>(patient, out var body))
            return required;

        if (WgOnOneArm(carrier, patient))
            return Math.Min(required, 1);

        return CharacterSizeMetrics.CarryHands(required, actor.Mass, body.Mass);
    }

    private EntityUid? Helper(EntityUid carrier, EntityUid patient)
    {
        return TryComp<WGCarryAssistComponent>(patient, out var offer)
            && offer.Helper != carrier && offer.Until >= _clock.CurTime
            && _config.GetCVar(CharacterSizeCVars.Handling) && _standingState.IsDown(patient)
            && CanHelp(offer.Helper, carrier) ? offer.Helper : null;
    }
}
