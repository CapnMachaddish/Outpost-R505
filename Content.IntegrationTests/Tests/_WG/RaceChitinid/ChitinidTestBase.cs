#nullable enable
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Shared._Onyx.Wounds;
using Content.Shared.Damage;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.RaceChitinid;

/// <summary>What the Chitinid tests share: a deck to stand on, and radiation to hand around.</summary>
public abstract class ChitinidTestBase : WolfmedGameTest
{
    protected const string Chitinid = "MobChitinid";

    /// <summary>
    /// Lays a row of floor from the test grid's tile to the right. The floor is open to the map's air: a grid of seven tiles
    /// or more gets an atmosphere of its own, and a closed floor would start out empty.
    /// </summary>
    protected void LayDeck(TestMapData map, int length)
    {
        var floor = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["PlatingSpace"].TileId);
        for (var x = 0; x <= length; x++)
        {
            SEntMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), floor);
        }
    }

    /// <summary>Spawns something in the middle of a tile of the deck.</summary>
    protected EntityUid Place(string prototype, TestMapData map, int x)
    {
        return SEntMan.SpawnAttachedTo(prototype, new EntityCoordinates(map.Grid.Owner, x + 0.5f, 0.5f));
    }

    /// <summary>Deals damage of one type, past resistances.</summary>
    protected void Hurt(EntityUid body, string type, float amount)
    {
        SEntMan.System<DamageableSystem>().TryChangeDamage(body, WolfmedScenario.Spec(type, amount), ignoreResistances: true);
    }

    protected float Radiation(EntityUid body)
    {
        return SEntMan.TryGetComponent<SystemicDamageComponent>(body, out var systemic)
               && systemic.Damage.DamageDict.TryGetValue("Radiation", out var amount)
            ? amount.Float()
            : 0f;
    }
}
