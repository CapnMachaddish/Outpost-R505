using Content.Server.Light.EntitySystems;
using Content.Server.Speech.EntitySystems;
using Content.Shared._WG.LazyActions;
using Content.Shared.Actions;
using Content.Shared.CombatMode;
using Content.Shared.CombatMode.Pacification;
using Robust.Shared.Configuration;
using Robust.Shared.Player;

namespace Content.Server._WG.LazyActions;

/// <summary>
/// Leaves a body without its combat and scream actions until a player is in it, and a light without its toggle
/// until somebody has it. An action is an entity, and only a player's client ever uses one.
/// </summary>
public sealed partial class WGLazyActionsSystem : SharedWGLazyActionsSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private HandheldLightSystem _lights = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private VocalSystem _vocal = default!;

    private bool _enabled;

    /// <inheritdoc/>
    public override bool ItemsWait => _enabled;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGLazyActionsCVars.Enabled, value => _enabled = value, true);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
    }

    /// <inheritdoc/>
    public override bool Waits(EntityUid body)
    {
        return _enabled && !HasComp<ActorComponent>(body);
    }

    /// <inheritdoc/>
    public override bool TryLeave(EntityUid body)
    {
        if (!Waits(body))
            return false;

        EnsureComp<ActionsComponent>(body);
        return true;
    }

    /// <summary>Runs whether the switch is on or not, for a body made while it was.</summary>
    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        var body = args.Entity;
        if (TerminatingOrDeleted(body))
            return;

        if (_combat.WGGiveAction(body) is { } combat && TryComp(body, out PacifiedComponent? pacified) && pacified.DisallowAllCombat)
            _actions.SetEnabled(combat, false);

        _vocal.WGGiveAction(body);
        _lights.WGGiveAction(body);
    }
}
