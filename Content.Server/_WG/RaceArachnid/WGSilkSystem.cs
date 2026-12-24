using System.Linq;
using Content.Server.Stack;
using Content.Shared._WG.Stealth;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Standing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceArachnid;

/// <summary>What everything an Arachnid does with silk asks first: a free body, silk in hand, and a tile in reach.</summary>
public sealed partial class WGSilkSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;

    private static readonly ProtoId<StackPrototype> Silk = "WebSilk";

    /// <summary>How far a weaver reaches. The far corner of the next tile over is 2.13 tiles from the middle of its own.</summary>
    public const float Reach = 2.2f;

    /// <summary>Whether a body is awake, uncuffed and, if asked, on its feet, telling it why not.</summary>
    public bool CanAct(EntityUid uid, bool standing = true, bool popup = true)
    {
        var refusal = !_mobState.IsAlive(uid) || HasComp<SleepingComponent>(uid) ? "wg-arachnid-refuse-out"
            : TryComp<CuffableComponent>(uid, out var cuffs) && !cuffs.CanStillInteract ? "wg-arachnid-refuse-cuffed"
            : standing && _standing.IsDown(uid) ? "wg-arachnid-refuse-down"
            : null;
        if (refusal == null)
            return true;

        if (popup)
            Tell(uid, refusal);
        return false;
    }

    /// <summary>Whether someone holds this much silk, telling them how much it takes.</summary>
    public bool HasSilk(EntityUid uid, int amount)
    {
        if (HeldSilk(uid) >= amount)
            return true;

        _popup.PopupEntity(Loc.GetString("wg-arachnid-refuse-silk", ("amount", amount)), uid, uid);
        return false;
    }

    /// <summary>Uses up held silk, all of it or none.</summary>
    public bool TrySpend(EntityUid uid, int amount)
    {
        if (!HasSilk(uid, amount))
            return false;

        foreach (var held in _hands.EnumerateHeld(uid).ToArray())
        {
            if (amount <= 0)
                break;

            if (!TryComp<StackComponent>(held, out var stack) || stack.StackTypeId != Silk.Id)
                continue;

            var used = Math.Min(amount, stack.Count);
            if (_stacks.Use(held, used, stack))
                amount -= used;
        }

        return true;
    }

    private int HeldSilk(EntityUid uid)
    {
        var count = 0;
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (TryComp<StackComponent>(held, out var stack) && stack.StackTypeId == Silk.Id)
                count += stack.Count;
        }

        return count;
    }

    /// <summary>Whether someone reaches a tile. What stands on the tile itself isn't in the way, but a wall before it is.</summary>
    public bool Reaches(EntityUid uid, Entity<MapGridComponent> grid, Vector2i tile)
    {
        var onTile = new HashSet<EntityUid>();
        foreach (var anchored in _maps.GetAnchoredEntities(grid, tile))
        {
            onTile.Add(anchored);
        }

        return _interaction.InRangeUnobstructed(uid, CenterOf(grid, tile), Reach, predicate: entity => onTile.Contains(entity));
    }

    /// <summary>
    /// Whoever's own middle is this close to the middle of a tile, or null. A lookup alone goes by how far their body
    /// reaches, which takes in someone on the next tile. A cloaked body isn't given away.
    /// </summary>
    public EntityUid? SomeoneAt(Entity<MapGridComponent> grid, Vector2i tile, float range, EntityUid? except = null)
    {
        var center = CenterOf(grid, tile);
        foreach (var other in _lookup.GetEntitiesInRange<MobStateComponent>(center, range, LookupFlags.Dynamic | LookupFlags.Sundries))
        {
            if (other.Owner != except && _transform.InRange(Transform(other).Coordinates, center, range) && !_cloaks.IsCloaked(other))
                return other.Owner;
        }

        return null;
    }

    /// <summary>The middle of a tile.</summary>
    public EntityCoordinates CenterOf(Entity<MapGridComponent> grid, Vector2i tile)
    {
        return _maps.GridTileToLocal(grid.Owner, grid.Comp, tile);
    }

    /// <summary>A popup only this player sees.</summary>
    public void Tell(EntityUid uid, string message)
    {
        _popup.PopupEntity(Loc.GetString(message), uid, uid);
    }
}
