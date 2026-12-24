using Content.Client.UserInterface.Systems.Character;
using Content.Client.Weapons.Melee;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.Input;
using Content.Shared.Movement.Systems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Components;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.MeleeCombat;

/// <summary>
/// Turns the heavy attack key into a windup for a fighter, then swings the heavy blow the way the body faces when the
/// windup ends. Also draws the melee telegraphs.
/// </summary>
public sealed partial class WGMeleeWindupInputSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MeleeWeaponSystem _melee = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGMeleeCombatSystem _combat = default!;

    /// <summary>Seconds between windup requests, so a refused one doesn't repeat every frame.</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(0.3);

    private TimeSpan _nextRequest;

    private WGMeleeOverlay _overlay = default!;
    private WGMeleeImpactOverlay _impactOverlay = default!;

    /// <summary>The windup the heavy blow was already sent for.</summary>
    private TimeSpan _releasedWindup;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WGMeleeOverlay(EntityManager, _timing, _prototypes);
        _impactOverlay = new WGMeleeImpactOverlay(EntityManager, _timing, _prototypes);
        _overlays.AddOverlay(_overlay);
        _overlays.AddOverlay(_impactOverlay);

        // C is shared between Dodge (while moving in combat mode) and Character Menu; suppress the UI when dodging.
        CommandBinds.Builder
            .BindBefore(ContentKeyFunctions.OpenCharacterMenu,
                new SuppressCharacterMenuWhileDodgingHandler(this),
                typeof(CharacterUIController))
            .Register<WGMeleeWindupInputSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGMeleeWindupInputSystem>();
        // Removing an overlay doesn't dispose it, and its shader pool with it.
        _overlays.RemoveOverlay(_overlay);
        _overlays.RemoveOverlay(_impactOverlay);
        _overlay.Dispose();
        _impactOverlay.Dispose();
    }

    private sealed class SuppressCharacterMenuWhileDodgingHandler(WGMeleeWindupInputSystem system) : InputCmdHandler
    {
        public override bool FireOutsidePrediction => true;

        public override bool HandleCmdMessage(IEntityManager entManager, Robust.Shared.Player.ICommonSession? session,
            Robust.Shared.Input.IFullInputCmdMessage message)
        {
            return system._player.LocalEntity is { } user &&
                   entManager.HasComponent<WGMeleeCombatantComponent>(user) &&
                   system._combat.CanFight(user) &&
                   (system._mover.GetWishDir(user).LengthSquared() > 1e-4f ||
                    system._combat.Stance(user)?.Sways == true); // a drunk one falls flat standing still
        }
    }

    /// <summary>
    /// Called by the melee system when the heavy key is down. Returns true when the windup takes the key, so no
    /// instant heavy blow is sent.
    /// </summary>
    public bool HandleHeavyInput(EntityUid user, EntityUid weapon, MeleeWeaponComponent melee)
    {
        if (user != _player.LocalEntity || !TryComp<WGMeleeCombatantComponent>(user, out var combatant) ||
            HasComp<AltFireMeleeComponent>(weapon))
            return false;

        if (combatant.WindupWeapon != null)
            return true;

        var now = _timing.CurTime;
        if (now < _nextRequest)
            return true;

        _nextRequest = now + RetryDelay;
        RaisePredictiveEvent(new WGHeavyWindupStartEvent(GetNetEntity(weapon)));
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_timing.IsFirstTimePredicted || _player.LocalEntity is not { } user ||
            !TryComp<WGMeleeCombatantComponent>(user, out var combatant) ||
            combatant.WindupWeapon is not { } windup ||
            _timing.CurTime < combatant.WindupEnd ||
            combatant.WindupStart == _releasedWindup)
            return;

        if (!_melee.TryGetWeapon(user, out var weapon, out var melee, out var attacker) || weapon != windup ||
            attacker != user || melee.NextAttack > _timing.CurTime)
            return;

        // Along the facing, not at the cursor: the body stops turning at the commit point, and the blow goes where the
        // wedge showed it would.
        var (position, rotation) = _transform.GetWorldPositionRotation(user);
        var origin = _transform.GetMapCoordinates(user);
        if (origin.MapId == MapId.Nullspace)
            return;

        var range = _combat.SwingRange(user, weapon, melee.Range);
        var way = (rotation + _combat.SplitOffset(user, combatant, weapon)).ToWorldVec();
        var aim = new MapCoordinates(position + way * range, origin.MapId);
        var coordinates = _map.TryFindGridAt(aim, out var grid, out _)
            ? _transform.ToCoordinates(grid, aim)
            : _transform.ToCoordinates(_map.GetMap(aim.MapId), aim);

        _releasedWindup = combatant.WindupStart;
        _melee.ClientHeavyAttack(user, coordinates, weapon, melee);
    }
}
