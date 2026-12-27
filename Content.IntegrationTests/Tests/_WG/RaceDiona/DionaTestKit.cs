#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>What the Diona tests share: a floor seven tiles square, and bodies that stay well on the airless map.</summary>
public static class DionaTestKit
{
    /// <summary>Lays a floor of one kind of tile.</summary>
    public static void LayFloor(IEntityManager entMan, ITileDefinitionManager tiles, Entity<MapGridComponent> grid, string tile)
    {
        var maps = entMan.System<SharedMapSystem>();
        var floor = new Tile(tiles[tile].TileId);
        for (var x = 0; x < 7; x++)
        {
            for (var y = 0; y < 7; y++)
            {
                maps.SetTile(grid, new Vector2i(x, y), floor);
            }
        }
    }

    /// <summary>The middle of a tile.</summary>
    public static EntityCoordinates At(EntityUid grid, int x, int y)
    {
        return new EntityCoordinates(grid, new Vector2(x + 0.5f, y + 0.5f));
    }

    /// <summary>Does what a click on an entry of the right-click menu does, if the menu has it.</summary>
    public static void Click<TVerb>(IEntityManager entMan, EntityUid user, EntityUid target, string text) where TVerb : Verb
    {
        var name = Loc.GetString(text);
        var verb = entMan.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(TVerb)).FirstOrDefault(entry => entry.Text == name);
        Assert.That(verb, Is.Not.Null, $"no '{name}' in the menu");
        verb!.Act!();
    }

    /// <summary>Hangs a gas tank on a nymph, as anyone can through its strip menu.</summary>
    public static EntityUid HangTank(IEntityManager entMan, EntityUid nymph)
    {
        var tank = entMan.SpawnAttachedTo("EmergencyOxygenTankFilled", entMan.GetComponent<TransformComponent>(nymph).Coordinates);
        Assert.That(entMan.System<InventorySystem>().TryEquip(nymph, tank, "suitstorage", silent: true, force: true), Is.True);
        return tank;
    }

    /// <summary>Gives a grid gravity, so that thrown things come to rest.</summary>
    public static void AddGravity(IEntityManager entMan, EntityUid grid)
    {
        var gravity = entMan.EnsureComponent<GravityComponent>(grid);
        gravity.Enabled = true;
        gravity.Inherent = true;
        entMan.Dirty(grid, gravity);
    }

    /// <summary>Takes away what the airless map would hurt.</summary>
    public static void Protect(IEntityManager entMan, EntityUid body)
    {
        entMan.RemoveComponent<AtmosExposedComponent>(body);
        entMan.RemoveComponent<BarotraumaComponent>(body);
        entMan.RemoveComponent<RespiratorComponent>(body);
    }
}
