#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Liquids;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.Planets;
using Content.Server._WG.RaceFeroxi.FinTow;
using Content.Server.Body.Systems;
using Content.Server.Parallax;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Planets;
using Content.Shared._WG.RaceFeroxi;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceFeroxi;

/// <summary>A swimmer who says yes is held up and towed, isn't taken down without air, and comes loose at a step or a hit.</summary>
[TestFixture]
[TestOf(typeof(WGFinTowSystem))]
public sealed class FinTowTest
{
    private const string OfferAlert = "WGFinTowOffer";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<WGPlanetSurfacePrototype> Neris = "WGSurfaceNeris";

    [Test]
    public async Task ATiredSwimmerIsHeldUpButNotTakenDown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var water = entMan.System<WGLiquidSystem>();
        var tows = entMan.System<WGFinTowSystem>();
        var (shark, human) = await Swim(pair);

        await server.WaitAssertion(() =>
        {
            var before = water.SwimmingModifiers(shark);
            Assert.That(tows.TryOffer(shark, human), Is.True);
            Assert.That(shark.Comp!.Passenger, Is.Null, "towed before they said yes");
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(human, OfferAlert), Is.True);
            Assert.That(shark.Comp!.Passenger, Is.EqualTo(human), "a yes did nothing");
            Assert.That(entMan.GetComponent<PullerComponent>(shark).Pulling, Is.EqualTo(human));

            var towing = water.SwimmingModifiers(shark);
            Assert.That(towing.Speed, Is.EqualTo(before.Speed * 0.75f).Within(0.001f));
            Assert.That(towing.Effort, Is.EqualTo(before.Effort * 2f).Within(0.001f));

            // Someone who can't stay up by themselves any more.
            var stamina = entMan.GetComponent<StaminaComponent>(human);
            entMan.System<StaminaSystem>().TakeStaminaDamage(human, stamina.CritThreshold - 0.05f - stamina.StaminaDamage, stamina, visual: false);
            Assert.That(WGSwimming.Reserve(stamina), Is.Zero, "they still have the strength to swim");
            Assert.That(water.HeadUnder(human, water.Contact(human)), Is.False, "the head goes under in a tow");

            var down = new WGSwimCrossAttemptEvent(false);
            entMan.EventBus.RaiseLocalEvent(shark, ref down);
            Assert.That(down.Cancelled, Is.True, "taken down without air");
            var up = new WGSwimCrossAttemptEvent(true);
            entMan.EventBus.RaiseLocalEvent(shark, ref up);
            Assert.That(up.Cancelled, Is.False, "not taken up");
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(shark.Comp!.Passenger, Is.EqualTo(human), "the tow ended by itself");
            var stamina = entMan.GetComponent<StaminaComponent>(human);
            Assert.That(stamina.StaminaDamage, Is.LessThan(stamina.CritThreshold - 0.1f), "they tire in a tow");

            var mover = entMan.GetComponent<InputMoverComponent>(human);
            mover.HeldMoveButtons = MoveButtons.Up;
            var step = new MoveInputEvent((human, mover), MoveButtons.None);
            entMan.EventBus.RaiseLocalEvent(human, ref step);
            AssertApart(entMan, shark, human);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlySomeoneAwakeWithAirForTheirOwnLungsGoesDown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var tows = entMan.System<WGFinTowSystem>();
        var (shark, human) = await Swim(pair);

        await server.WaitAssertion(() =>
        {
            var here = entMan.GetComponent<TransformComponent>(human).Coordinates;
            var other = entMan.SpawnAttachedTo("MobHuman", here);
            Assert.That(tows.HasAir(human), Is.False);
            Wear(entMan, human, "DoubleEmergencyOxygenTankFilled");
            Wear(entMan, other, "DoubleEmergencyNitrogenTankFilled");
            Assert.That(tows.HasAir(human), Is.True, "a human can't breathe from an oxygen tank");
            Assert.That(tows.HasAir(other), Is.False, "a tank of nitrogen counts as air for a human");

            Assert.That(tows.TryOffer(shark, human), Is.True);
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(human, OfferAlert), Is.True);
            var down = new WGSwimCrossAttemptEvent(false);
            entMan.EventBus.RaiseLocalEvent(shark, ref down);
            Assert.That(down.Cancelled, Is.False, "refused someone awake with air");

            Assert.That(entMan.System<SleepingSystem>().TrySleeping(human), Is.True);
            down = new WGSwimCrossAttemptEvent(false);
            entMan.EventBus.RaiseLocalEvent(shark, ref down);
            Assert.That(down.Cancelled, Is.True, "taken down asleep");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AHitOnEitherBreaksTheHold()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (shark, human) = await Swim(pair);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<WGFinTowSystem>().TryOffer(shark, human), Is.True);
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(human, OfferAlert), Is.True);
            var hit = new DamageSpecifier(server.ProtoMan.Index(Blunt), 8);
            Assert.That(entMan.System<DamageableSystem>().TryChangeDamage(human, hit), Is.Not.Null);
            AssertApart(entMan, shark, human);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<WGFinTowSystem>().TryOffer(shark, human), Is.True);
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(human, OfferAlert), Is.True);
            var hit = new DamageSpecifier(server.ProtoMan.Index(Blunt), 8);
            Assert.That(entMan.System<DamageableSystem>().TryChangeDamage(shark, hit), Is.Not.Null);
            AssertApart(entMan, shark, human);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SomeoneWithGillsGoesDownAndUpAlong()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ocean = entMan.System<WGOceanSystem>();
        var layers = new List<EntityUid>();
        EntityUid top = default, bed = default, friend = default;
        Entity<WGFinTowComponent> shark = default;
        await PlanetFixture.EnableFeature(pair);
        try
        {
            await server.WaitAssertion(() =>
            {
                var built = entMan.System<WGPlanetNetworkSystem>().BuildNetwork(server.ProtoMan.Index(Neris), Vector2.Zero, "Neris", null);
                var network = entMan.GetComponent<WGPlanetNetworkComponent>(built!.Value);
                layers.AddRange(network.Layers);
                top = layers[0];
                bed = network.LowerLayers[0];
                var grid = entMan.GetComponent<MapGridComponent>(top);
                var lower = entMan.GetComponent<MapGridComponent>(bed);
                var maps = entMan.System<SharedMapSystem>();
                var biomes = entMan.System<BiomeSystem>();
                var at = new Vector2i(64, 64);
                biomes.WgLoadStairsLanding((top, entMan.GetComponent<BiomeComponent>(top), grid), at);
                biomes.WgLoadStairsLanding((bed, entMan.GetComponent<BiomeComponent>(bed), lower), at);
                var sea = new Tile(server.ResolveDependency<ITileDefinitionManager>()["WGSea"].TileId);
                for (var x = -2; x <= 2; x++)
                {
                    for (var y = -2; y <= 2; y++)
                    {
                        maps.SetTile(top, grid, at + new Vector2i(x, y), sea);
                    }
                }

                var uid = entMan.SpawnAttachedTo("MobFeroxi", maps.GridTileToLocal(top, grid, at));
                shark = (uid, entMan.GetComponent<WGFinTowComponent>(uid));
                friend = entMan.SpawnAttachedTo("MobFeroxi", maps.GridTileToLocal(top, grid, at + Vector2i.Right));
            });
            await PlanetFixture.RunWorldSeconds(pair, 0.2f);

            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.System<WGFinTowSystem>().TryOffer(shark, friend), Is.True);
                Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(friend, OfferAlert), Is.True);
            });

            // The pull's joint is only made in the next physics step.
            await PlanetFixture.RunWorldSeconds(pair, 0.2f);
            await server.WaitAssertion(() => Assert.That(ocean.TryCross(shark, false), Is.True, "the dive was refused"));
            await PlanetFixture.RunWorldSeconds(pair, 1.5f);

            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.GetComponent<TransformComponent>(shark).MapUid, Is.EqualTo(bed));
                Assert.That(entMan.GetComponent<TransformComponent>(friend).MapUid, Is.EqualTo(bed), "the passenger was left behind");
                Assert.That(shark.Comp!.Passenger, Is.EqualTo(friend), "the dive ended the tow");
                Assert.That(entMan.GetComponent<PullerComponent>(shark).Pulling, Is.EqualTo(friend), "the pull wasn't taken up again");

                // Nobody is left on the bottom who can't get up by themselves.
                Assert.That(entMan.System<SleepingSystem>().TrySleeping(friend), Is.True);
                entMan.EventBus.RaiseLocalEvent(shark, new WGLetGoFinAlertEvent());
                Assert.That(shark.Comp!.Passenger, Is.EqualTo(friend), "a sleeper was let go of below");
            });
            await PlanetFixture.RunWorldSeconds(pair, 1.5f);

            await server.WaitAssertion(() =>
            {
                Assert.That(shark.Comp!.Passenger, Is.EqualTo(friend), "falling asleep below ended the tow");
                Assert.That(ocean.TryCross(shark, true), Is.True, "a sleeper can't be brought up");
            });
            await PlanetFixture.RunWorldSeconds(pair, 1.5f);

            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.GetComponent<TransformComponent>(friend).MapUid, Is.EqualTo(top), "the passenger was left below");
                Assert.That(shark.Comp!.Passenger, Is.EqualTo(friend));
            });
        }
        finally
        {
            if (layers.Count > 0)
                await PlanetFixture.Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Puts on a mask and a tank, and turns the internals on.</summary>
    private static void Wear(IEntityManager entMan, EntityUid uid, string tank)
    {
        var here = entMan.GetComponent<TransformComponent>(uid).Coordinates;
        var inventory = entMan.System<InventorySystem>();
        Assert.That(inventory.TryEquip(uid, entMan.SpawnAttachedTo("ClothingMaskBreath", here), "mask", silent: true, force: true), Is.True);
        Assert.That(inventory.TryEquip(uid, entMan.SpawnAttachedTo(tank, here), "belt", silent: true, force: true), Is.True);
        Assert.That(entMan.System<InternalsSystem>().ToggleInternals(uid, uid, force: true), Is.True);
    }

    private static void AssertApart(IEntityManager entMan, Entity<WGFinTowComponent> shark, EntityUid human)
    {
        Assert.Multiple(() =>
        {
            Assert.That(shark.Comp!.Passenger, Is.Null, "the tow goes on");
            Assert.That(entMan.GetComponent<PullerComponent>(shark).Pulling, Is.Null, "the pull goes on");
            Assert.That(entMan.HasComponent<WGSwimTowComponent>(shark), Is.False);
            Assert.That(entMan.HasComponent<WGSwimTowComponent>(human), Is.False);
            Assert.That(entMan.HasComponent<WGFinPassengerComponent>(human), Is.False);
        });
    }

    private static async Task<(Entity<WGFinTowComponent> Shark, EntityUid Human)> Swim(TestPair pair)
    {
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid shark = default, human = default;
        await pair.Server.WaitAssertion(() =>
        {
            FeroxiTestSea.Lay(pair, map);
            shark = FeroxiTestSea.SpawnAt(pair, map, "MobFeroxi", 0);
            human = FeroxiTestSea.SpawnAt(pair, map, "MobHuman", 1);
        });
        await pair.RunTicksSync(5);
        return ((shark, entMan.GetComponent<WGFinTowComponent>(shark)), human);
    }
}
