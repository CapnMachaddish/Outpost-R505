using Content.Server._WG.BodyRig;
using Content.Shared._Goobstation.MantisBlades;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Vehicles.Base;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Augments;

/// <summary>
/// Deploys the implant in the active hand's arm when its owner presses use with that hand empty, for players who set
/// <see cref="WGAugmentCVars.UseKeyDeploys"/>. An implant with several items opens its wheel. Not while driving, where
/// the same key sounds the horn.
/// </summary>
public sealed partial class WGAugmentDeployKeySystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private BodyRigSystem _bodyRig = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetConfigurationManager _netConfig = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedBodySystem _body = default!;

    public override void Initialize()
    {
        base.Initialize();
        CommandBinds.Builder
            .BindBefore(ContentKeyFunctions.UseItemInHand, new PointerInputCmdHandler(OnUsePressed), typeof(SharedHandsSystem))
            .Register<WGAugmentDeployKeySystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGAugmentDeployKeySystem>();
    }

    private bool OnUsePressed(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        // Handled only when something deployed, or the hands system would then use the item that just came out.
        return session?.AttachedEntity is { } user
               && _netConfig.GetClientCVar(session.Channel, WGAugmentCVars.UseKeyDeploys)
               && TryDeploy(user);
    }

    /// <summary>Uses the action of the first deployable implant in the active hand or its arm, if the hand is empty.</summary>
    public bool TryDeploy(EntityUid user)
    {
        if (HasComp<RiderComponent>(user) || TryComp<RMCVehicleOperatorComponent>(user, out var driver) && driver.Vehicle != null)
            return false;

        if (!TryComp<HandsComponent>(user, out var hands) || hands.ActiveHand is not { HeldEntity: null } hand)
            return false;

        foreach (var (part, comp) in _body.GetBodyChildren(user))
        {
            if (comp.PartType is not (BodyPartType.Arm or BodyPartType.Hand) || !Feeds(user, (part, comp), hand))
                continue;

            foreach (var implant in AllComps<WGDeployableImplantComponent>(part))
            {
                if (TryUse(user, implant.ActionEntity))
                    return true;
            }

            if (TryComp<MantisBladeArmComponent>(part, out var mantis) && TryUse(user, mantis.ActionUid))
                return true;
        }

        return false;
    }

    /// <summary>Whether a part's implants fold out into this hand.</summary>
    private bool Feeds(EntityUid user, Entity<BodyPartComponent> part, Hand hand)
    {
        if (_bodyRig.IsFitted(user))
            return _bodyRig.HandOf(user, part) == hand.Name;

        return hand.Location == part.Comp.Symmetry switch
        {
            BodyPartSymmetry.Left => HandLocation.Left,
            BodyPartSymmetry.Right => HandLocation.Right,
            _ => HandLocation.Middle,
        };
    }

    /// <summary>
    /// Uses an implant's own action, under the checks a click on it gets. True if that moved its item or opened its
    /// wheel; false if the implant refused, as one locked by an EMP does.
    /// </summary>
    private bool TryUse(EntityUid user, EntityUid? action)
    {
        if (action is not { } uid
            || !_actions.TryGetActionData(uid, out var data, false)
            || data.AttachedEntity != user
            || !_actions.ValidAction(data)
            || data.CheckConsciousness && !_blocker.CanConsciouslyPerformAction(user)
            || data.CheckCanInteract && !_blocker.CanInteract(user, null))
            return false;

        // The action keeps one event and raises it again on every use.
        var toggle = data.BaseEvent as WGToggleDeployableImplantEvent;
        if (toggle != null)
            toggle.WheelOpened = false;

        _actions.PerformAction(user, null, uid, data, data.BaseEvent, _timing.CurTime, false);
        return data.BaseEvent is { Handled: true } || toggle is { WheelOpened: true };
    }
}
