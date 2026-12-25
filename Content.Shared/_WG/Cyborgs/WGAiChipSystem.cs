using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;

namespace Content.Shared._WG.Cyborgs;

/// <summary>
/// Keeps an AI from building itself bodies: a cyborg it drives can't pick up the network device that lets an AI take a
/// cyborg, or fit one to a chassis.
/// </summary>
public sealed partial class WGAiChipSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AiRemoteBrainComponent, BeforeRangedInteractEvent>(OnBeforeInteract);
    }

    // For one that was in hand before the AI took the cyborg.
    private void OnBeforeInteract(Entity<AiRemoteBrainComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (!args.Handled && args.CanReach && HasComp<BorgChassisComponent>(args.Target) && Refuses(args.User, ent))
            args.Handled = true;
    }

    /// <summary>Whether the item is a network device and the user a cyborg an AI drives, who is then told why not.</summary>
    public bool Refuses(EntityUid user, EntityUid item)
    {
        if (!HasComp<AiRemoteBrainComponent>(item) || !IsAiDriven(user))
            return false;

        _popup.PopupClient(Loc.GetString("wg-borg-ai-chip-refused"), user, user);
        return true;
    }

    /// <summary>Whether a cyborg runs on a network device in place of a brain, so that only an AI can be driving it.</summary>
    public bool IsAiDriven(EntityUid borg)
    {
        // The server's word only: clients don't get the controller.
        if (TryComp<AiRemoteControllerComponent>(borg, out var remote) && remote.AiHolder != null)
            return true;

        // Startup creates the container, so a chassis the client has just received may not have it yet.
        return TryComp<BorgChassisComponent>(borg, out var chassis) && chassis.BrainContainer != null
            && HasComp<AiRemoteBrainComponent>(chassis.BrainEntity);
    }
}
