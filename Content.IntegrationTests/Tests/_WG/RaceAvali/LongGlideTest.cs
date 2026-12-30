#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.GroundCover;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._CE.ZLevels.Core.EntitySystems;
using Content.Shared._CE.ZLevels.Flight;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.RaceAvali.LongGlide;
using Content.Shared.ActionBlocker;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.RaceAvali;

/// <summary>An Avali that is ready for it glides down slowly and unhurt. One that isn't, or is hit, falls as before.</summary>
[TestFixture]
[TestOf(typeof(WGGlideSystem))]
public sealed class LongGlideTest
{
    private static readonly ProtoId<DamageTypePrototype> BluntProto = "Blunt";

    [Test]
    public async Task AReadyAvaliGlidesDownUnhurt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var (layers, avali) = await Drop(pair, ready: true);
        var glide = entMan.GetComponent<WGGlideComponent>(avali);

        await pair.RunSeconds(4);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(glide.Gliding, Is.True, "it is not gliding");
                Assert.That(entMan.System<ActionBlockerSystem>().CanInteract(avali, null), Is.False, "it has its hands free");
                Assert.That(entMan.System<CESharedZFlightSystem>().TryActivateFlight(avali), Is.False, "it climbed out of a glide");
                Assert.That(entMan.System<CESharedZLevelsSystem>().DistanceToGround(avali), Is.GreaterThan(0.1f), "it came down too fast");
            });
        });

        await pair.RunSeconds(4);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(glide.Gliding, Is.False, "it never landed");
                Assert.That(entMan.GetComponent<TransformComponent>(avali).MapUid, Is.EqualTo(layers[0]));
                Assert.That(Travelled(entMan, avali), Is.GreaterThan(8f), "it did not cover ground");
                Assert.That(Blunt(entMan, avali), Is.Zero, "the landing hurt");
                Assert.That(entMan.HasComponent<KnockedDownComponent>(avali), Is.False, "it did not land on its feet");
                Assert.That(entMan.System<ActionBlockerSystem>().CanInteract(avali, null), Is.True, "it is still held after landing");
            });
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnAvaliThatDidNotAskFalls()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var (layers, avali) = await Drop(pair, ready: false);

        await pair.RunSeconds(2);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<WGGlideComponent>(avali).Gliding, Is.False);
                Assert.That(entMan.System<CESharedZLevelsSystem>().DistanceToGround(avali), Is.LessThan(0.1f), "it hung in the air");
                Assert.That(Blunt(entMan, avali), Is.GreaterThan(0f), "the fall was free");
            });
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AHitFoldsTheWings()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var (layers, avali) = await Drop(pair, ready: true);

        await pair.RunSeconds(1);
        await pair.Server.WaitAssertion(() =>
        {
            var glide = entMan.GetComponent<WGGlideComponent>(avali);
            Assert.That(glide.Gliding, Is.True);
            var blunt = pair.Server.ProtoMan.Index<DamageTypePrototype>(BluntProto);
            entMan.System<DamageableSystem>().TryChangeDamage(avali, new DamageSpecifier(blunt, 5), true);
            Assert.That(glide.Gliding, Is.False, "a hit did not fold the wings");
        });

        await pair.RunSeconds(1.5f);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGGlideComponent>(avali).Gliding, Is.False, "the wings opened again in the same fall");
            Assert.That(entMan.System<CESharedZLevelsSystem>().DistanceToGround(avali), Is.LessThan(0.1f), "it did not fall");
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReadyingInMidFallIsTooLate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var (layers, avali) = await Drop(pair, ready: false);

        await pair.RunTicksSync(5);
        await pair.Server.WaitPost(() =>
            entMan.System<WGGlideSystem>().SetReady((avali, entMan.GetComponent<WGGlideComponent>(avali)), true));
        await pair.RunSeconds(2);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGGlideComponent>(avali).Gliding, Is.False);
            Assert.That(Blunt(entMan, avali), Is.GreaterThan(0f), "a glide begun in mid fall took the landing away");
            Assert.That(entMan.GetComponent<WGGlideComponent>(avali).Spent, Is.False, "the next fall can't be a glide");
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WingsDoNotOpenInAFallFromOrbit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var (layers, avali) = await Drop(pair, ready: true, fromOrbit: true);

        var glided = false;
        var landed = false;
        for (var i = 0; i < 150 && !landed; i++)
        {
            await pair.RunTicksSync(2);
            await pair.Server.WaitPost(() =>
            {
                glided |= entMan.GetComponent<WGGlideComponent>(avali).Gliding;
                landed = entMan.GetComponent<TransformComponent>(avali).MapUid == layers[0]
                         && entMan.GetComponent<MobStateComponent>(avali).CurrentState != MobState.Alive;
            });
        }

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(glided, Is.False, "it glided down from orbit");
            Assert.That(landed, Is.True, "the fall from orbit did not knock it out");
            Assert.That(entMan.System<SharedBodySystem>().GetBodyChildrenOfType(avali, BodyPartType.Leg).Count(), Is.EqualTo(1), "the fall from orbit cost it no leg");
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AHardsuitIsTooHeavy()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var avali = entMan.SpawnAttachedTo("MobAvali", map.GridCoords);
            var suit = entMan.SpawnAttachedTo("ClothingOuterHardsuitEngineering", map.GridCoords);
            Entity<WGGlideComponent> glide = (avali, entMan.GetComponent<WGGlideComponent>(avali));
            Assert.That(entMan.System<InventorySystem>().TryEquip(avali, suit, "outerClothing", force: true), Is.True);
            entMan.System<WGGlideSystem>().SetReady(glide, true);
            Assert.That(glide.Comp.Ready, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AFlightThatCannotBecomeAGlideGoesOn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid avali = default;

        await pair.Server.WaitAssertion(() =>
        {
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));
            avali = entMan.SpawnAttachedTo("MobAvali", map.GridCoords);
            entMan.System<WGGlideSystem>().SetReady((avali, entMan.GetComponent<WGGlideComponent>(avali)), true);
            Assert.That(entMan.System<CESharedZFlightSystem>().TryActivateFlight(avali), Is.True);
            entMan.System<StaminaSystem>().TakeStaminaDamage(avali, 95f, visual: false);

            // Too heavy to glide in. A hardsuit would end the flight itself.
            var suit = entMan.SpawnAttachedTo("ClothingOuterSuitFire", map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(avali, suit, "outerClothing", force: true), Is.True);
        });
        await pair.RunSeconds(1);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<StaminaComponent>(avali).StaminaDamage, Is.GreaterThanOrEqualTo(94f), "precondition: not out of breath");
            Assert.That(entMan.GetComponent<CEZFlyerComponent>(avali).Active, Is.True, "dropped out of the air with no glide to follow");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Lets an Avali go in the air one level over a planet's ground, or in its orbit.</summary>
    private static async Task<(List<EntityUid> Layers, EntityUid Avali)> Drop(TestPair pair, bool ready, bool fromOrbit = false)
    {
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        await LayTiles(pair, layers[0], new Vector2i(-24, -24), new Vector2i(24, 24));
        var entMan = pair.Server.EntMan;
        EntityUid avali = default;
        await pair.Server.WaitPost(() =>
        {
            avali = entMan.SpawnAttachedTo("MobAvali", new EntityCoordinates(layers[0], new Vector2(0.5f)));
            var meta = entMan.GetComponent<MetaDataComponent>(avali);
            if (meta.EntityLifeStage < EntityLifeStage.MapInitialized)
                entMan.RunMapInit(avali, meta);

            if (ready)
                entMan.System<WGGlideSystem>().SetReady((avali, entMan.GetComponent<WGGlideComponent>(avali)), true);
        });
        await pair.RunTicksSync(5);

        // Ready on the ground, then over the edge.
        await pair.Server.WaitPost(() => entMan.System<SharedTransformSystem>().SetCoordinates(avali,
            new EntityCoordinates(fromOrbit ? layers[^1] : layers[1], new Vector2(fromOrbit ? 3.5f : 0.5f))));
        if (fromOrbit)
            await pair.Server.WaitPost(() => entMan.System<CESharedZLevelsSystem>().SetZVelocity(avali, -2f));

        return (layers, avali);
    }

    private static float Travelled(IEntityManager entMan, EntityUid uid)
    {
        return (entMan.System<SharedTransformSystem>().GetWorldPosition(uid) - new Vector2(0.5f)).Length();
    }

    private static float Blunt(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<DamageableComponent>(uid).Damage.DamageDict.TryGetValue(BluntProto.Id, out var blunt) ? blunt.Float() : 0f;
    }
}
