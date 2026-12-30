using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Sends an AI back to its core as the cyborg it is out in dies, and keeps it out of dead ones: moving in a dead body makes a
/// ghost of its player.
/// </summary>
public sealed partial class WGAiShellDeathSystem : EntitySystem
{
    [Dependency] private AiRemoteControlSystem _remotes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGBorgRadioKeysServerSystem _radioKeys = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AiRemoteControllerComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    private void OnMobStateChanged(Entity<AiRemoteControllerComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || ent.Comp.AiHolder is not { } ai)
            return;

        _remotes.ReturnMindIntoAi(ent);
        _radioKeys.RestoreAfterAi(ent);
        if (ent.Comp.AiHolder == null)
            _popup.PopupCursor(Loc.GetString("wg-ai-shell-died"), ai, PopupType.LargeCaution);
    }

    /// <summary>Whether a cyborg is dead and so can't be driven, which the AI is told.</summary>
    public bool RefusesDead(EntityUid ai, EntityUid borg)
    {
        if (!_mobState.IsDead(borg))
            return false;

        _popup.PopupCursor(Loc.GetString("wg-ai-shell-dead"), ai, PopupType.Medium);
        return true;
    }
}
