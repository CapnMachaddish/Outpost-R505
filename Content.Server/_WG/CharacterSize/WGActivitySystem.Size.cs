using Content.Server.Carrying;
using Content.Shared._WG.CharacterSize;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.Activity;

public sealed partial class WGActivitySystem
{
    [Dependency] private SharedCharacterSizeSystem _sizes = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;

    /// <summary>Sample actual exertion at the activity cadence. Leave a reserve and never exhaust a resting body.</summary>
    private void Exert(EntityUid uid)
    {
        var rate = _config.GetCVar(CharacterSizeCVars.Exertion);
        if (rate <= 0f || !_sizes.MovementEnabled
            || !TryComp<StaminaComponent>(uid, out var stamina)
            || !TryComp<PhysicsComponent>(uid, out var physics) || physics.LinearVelocity.LengthSquared() < 0.1f)
            return;

        var effort = _sizes.Motion(uid).Effort;
        var cost = 0f;
        if (TryComp<CarryingComponent>(uid, out var carrying))
        {
            var share = HasComp<WGCarryAssistComponent>(carrying.Carried) ? 0.5f : 1f;
            cost += 0.5f * share * _sizes.LoadRatio(uid, carrying.Carried);
        }

        var xform = Transform(uid);
        if (xform.GridUid is { } grid && TryComp<MapGridComponent>(grid, out var map)
            && _map.TryGetTileRef(grid, map, xform.Coordinates, out var tile)
            && _tiles[tile.Tile.TypeId].ID is "FloorWater" or "FloorRiverbed")
            cost += 0.5f * effort;

        if (cost <= 0f)
            return;

        var limit = stamina.CritThreshold * 0.35f;
        if (_stamina.GetStaminaDamage(uid, stamina) < limit)
            _stamina.TakeStaminaDamage(uid, cost * rate, stamina, visual: false, damageLimit: limit);
    }
}
