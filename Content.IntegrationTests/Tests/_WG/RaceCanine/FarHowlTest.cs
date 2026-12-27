#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.FarCall;
using Content.Server._WG.PlayerAsk;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.FarCall;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceCanine;

/// <summary>A howl carries through air, less through walls and not through space, and only another Canine can answer it.</summary>
[TestFixture]
[TestOf(typeof(WGFarCallSystem))]
public sealed class FarHowlTest
{
    private const string Canine = "WGMobCanine";
    private const string Answer = "WGFarHowlAnswer";

    /// <summary>A test map with air everywhere.</summary>
    public static async Task<TestMapData> Airy(TestPair pair)
    {
        var map = await pair.CreateTestMap();
        await pair.Server.WaitPost(() =>
        {
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            pair.Server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
        });
        return map;
    }

    [Test]
    public async Task CarriesAndIsAnswered()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await Airy(pair);
        var calls = server.System<WGFarCallSystem>();
        var ask = server.System<WGPlayerAskSystem>();
        var howl = server.ResolveDependency<IPrototypeManager>().Index<WGFarCallPrototype>("WGFarHowl");

        EntityUid caller = default, near = default, far = default, fox = default;
        await server.WaitPost(() =>
        {
            EntityUid Spawn(string mob, float x, float y)
            {
                var uid = entMan.Spawn(mob, new MapCoordinates(new Vector2(x, y), map.MapId));
                server.System<SharedGodmodeSystem>().EnableGodmode(uid);
                return uid;
            }

            caller = Spawn(Canine, 0.5f, 0.5f);
            near = Spawn(Canine, 0.5f, 20.5f);
            far = Spawn(Canine, 0.5f, -(howl.Range + 10f));
            fox = Spawn("MobVulpkanin", 5.5f, 20.5f);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(calls.Reach(caller, near, howl), Is.EqualTo(20f).Within(0.5f));
            Assert.That(calls.Reach(caller, far, howl), Is.Null, "the howl carried past its range");
            Assert.That(calls.WayTo(near, caller), Is.EqualTo(Direction.South));
            var heard = calls.SoundOffset(near, Direction.South);
            Assert.That((heard - new Vector2(0f, -6f)).Length(), Is.LessThan(0.01f), "the sound tells more than the side it came from");
            Assert.That(calls.TryStart((caller, entMan.GetComponent<WGFarCallerComponent>(caller))), Is.True);
            Assert.That(ask.TryAccept(near, Answer), Is.False, "the howl was out before the breath for it");
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<SharedActionsSystem>().TryGetActionData(entMan.GetComponent<WGFarCallerComponent>(caller).ActionEntity, out var action));
            Assert.That(action!.Cooldown, Is.Not.Null, "the howl has no cooldown");
            Assert.That(ask.TryAccept(far, Answer), Is.False, "someone out of earshot was asked");
            Assert.That(ask.TryAccept(fox, Answer), Is.False, "a Vulpkanin was asked");
            Assert.That(ask.TryAccept(near, Answer), Is.True, "a Canine in earshot could not answer");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WallsMuffleIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await Airy(pair);
        var calls = server.System<WGFarCallSystem>();
        var howl = server.ResolveDependency<IPrototypeManager>().Index<WGFarCallPrototype>("WGFarHowl");

        await server.WaitAssertion(() =>
        {
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = 0; x <= 10; x++)
            {
                server.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), new Tile(plating));
            }

            var caller = entMan.SpawnAttachedTo(Canine, new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            var near = entMan.SpawnAttachedTo(Canine, new EntityCoordinates(map.Grid.Owner, 10.5f, 0.5f));
            var open = calls.Reach(caller, near, howl);
            entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid.Owner, 5.5f, 0.5f));

            Assert.That(open, Is.EqualTo(10f).Within(0.5f));
            Assert.That(calls.Reach(caller, near, howl), Is.EqualTo(open + howl.WallLoss).Within(0.5f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NothingInSpace()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var caller = entMan.Spawn(Canine, new MapCoordinates(new Vector2(20f, 20f), map.MapId));
            Assert.That(server.System<WGFarCallSystem>().TryStart((caller, entMan.GetComponent<WGFarCallerComponent>(caller))), Is.False,
                "a Canine howled in space");
        });

        await pair.CleanReturnAsync();
    }
}
