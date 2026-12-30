using System.Linq;
using Content.Server.NPC.HTN;
using Content.Server.Spreader;
using Content.Server._WG.StationProtection; // WOLFGATE(StationProtection)
using Content.Shared._Mono;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map.Components;

namespace Content.Server._Mono;

/// <summary>
/// System that handles the GridGodModeComponent, which applies GodMode to all non-organic entities on a grid.
/// </summary>
public sealed partial class GridGodModeSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private WGStationProtectionSystem _wgProtection = default!; // WOLFGATE(StationProtection)
    [Dependency] private SharedMindSystem _mind = default!;

    // WOLFGATE START: Central's cobwebs and wooden barricades can be cleared away
    private static readonly HashSet<string> WgBreakable = new()
    {
        "Cobweb1",
        "Cobweb2",
        "Barricade",
        "BarricadeBlock",
        "BarricadeDirectional",
    };
    // WOLFGATE END

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GridGodModeComponent, MapInitEvent>(OnGridGodModeMapInit);
        SubscribeLocalEvent<GridGodModeComponent, ComponentShutdown>(OnGridGodModeShutdown);
    }

    private void OnGridGodModeMapInit(EntityUid uid, GridGodModeComponent component, MapInitEvent args)
    {
        // Verify this is applied to a grid
        if (!HasComp<MapGridComponent>(uid))
        {
            Log.Warning($"GridGodModeComponent applied to non-grid entity {ToPrettyString(uid)}");
            return;
        }

        // Find all entities on the grid and apply GodMode to them if they're not organic
        var allEntitiesOnGrid = _lookup.GetEntitiesIntersecting(uid).ToHashSet();

        foreach (var entity in allEntitiesOnGrid)
        {
            // Skip the grid itself
            if (entity == uid)
                continue;

            ProcessEntityOnGrid(uid, entity, component);
        }
    }

    private void OnGridGodModeShutdown(EntityUid uid, GridGodModeComponent component, ref ComponentShutdown args) // WOLFGATE(EngineCompat): engine v297 raises ComponentShutdown by-ref
    {
        // When the component is removed, remove GodMode from all protected entities
        foreach (var entity in component.ProtectedEntities.ToList())
        {
            if (EntityManager.EntityExists(entity))
            {
                RemoveGodMode(entity);
            }
        }

        component.ProtectedEntities.Clear();
    }

    /// <summary>
    /// Process an entity on a grid and apply GodMode if appropriate
    /// </summary>
    private void ProcessEntityOnGrid(EntityUid gridUid, EntityUid entityUid, GridGodModeComponent component)
    {
        // Don't apply GodMode to organic entities, ghosts, npcs, or kudzu
        if (IsOrganic(entityUid) || HasComp<GhostComponent>(entityUid) || HasComp<KudzuComponent>(entityUid))
            return;

        if (Prototype(entityUid) is { } proto && WgBreakable.Contains(proto.ID)) // WOLFGATE: those are left out of the protection
            return;

        ApplyGodMode(gridUid, entityUid, component);
    }

    /// <summary>
    /// Applies GodMode to an entity and adds it to the protected entities list
    /// </summary>
    private void ApplyGodMode(EntityUid gridUid, EntityUid entityUid, GridGodModeComponent component)
    {
        // Skip if the entity is already protected
        if (component.ProtectedEntities.Contains(entityUid))
            return;

        // Apply GodMode
        // WOLFGATE(StationProtection) START: a part is protected while it is on the station
        // _godmode.EnableGodmode(entityUid);
        if (!_wgProtection.GiveGodmode(entityUid))
            return;
        // WOLFGATE END
        component.ProtectedEntities.Add(entityUid);
    }

    /// <summary>
    /// Removes GodMode from an entity
    /// </summary>
    private void RemoveGodMode(EntityUid entityUid)
    {
        // WOLFGATE(StationProtection) START: only the godmode the station gave
        // if (HasComp<GodmodeComponent>(entityUid))
        // {
        //     _godmode.DisableGodmode(entityUid);
        // }
        _wgProtection.TakeGodmode(entityUid);
        // WOLFGATE END
    }

    /// <summary>
    /// Checks if an entity is organic (i.e., has a mind or is a mob)
    /// </summary>
    private bool IsOrganic(EntityUid entityUid)
    {
        // Skip ghosts
        if (HasComp<GhostComponent>(entityUid))
            return false;

        // Check if we have a player entity that's either still around or alive and may come back
        if (_mind.TryGetMind(entityUid, out var mind, out var mindComp) && !_mind.IsCharacterDeadPhysically(mindComp))
        {
            return true;
        }

        // Also consider anything with a MobStateComponent as organic
        if (HasComp<MobStateComponent>(entityUid))
        {
            return true;
        }

        // Also check for anything with HTN such as NPCs, such as turrets.
        if (HasComp<HTNComponent>(entityUid))
        {
            return true;
        }

        return false;
    }
}
