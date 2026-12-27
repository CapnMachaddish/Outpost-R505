#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._Mono.Cloning;
using Content.Server._WG.RaceDiona;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.GameTicking;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>Extra nymphs bud, work, fall off and come back, and the body's own size comes back with them gone.</summary>
[TestFixture]
[TestOf(typeof(WGCrowdSystem))]
public sealed class CrowdTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobDiona
  id: WGTestDionaCrowd
  components:
  - type: WGCrowd
    budTime: 1
    interval: 1
    nurseDelay: 0.5
    barkStun: 1
    nurseTime: 3

- type: entity
  id: WGTestDionaCrowdLamp
  components:
  - type: PointLight
    radius: 8
    energy: 8
";

    [Test]
    public async Task BudsPostsAndSheds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var crowds = entMan.System<WGCrowdSystem>();

        Entity<WGCrowdComponent> diona = default;
        EntityUid attacker = default;
        var height = 0f;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            diona = Place(entMan, map.Grid);
            attacker = entMan.SpawnAttachedTo("MobHuman", DionaTestKit.At(map.Grid, 5, 5));
            height = entMan.GetComponent<HumanoidAppearanceComponent>(diona).Height;
            entMan.SpawnAttachedTo("WGTestDionaCrowdLamp", DionaTestKit.At(map.Grid, 3, 3));
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(diona.Comp!.Extras, Has.Count.EqualTo(3), "didn't bud three, or didn't stop there");
            Assert.That(entMan.GetComponent<HumanoidAppearanceComponent>(diona).Height, Is.EqualTo(height * 1.24f).Within(0.01f));

            var cloning = entMan.System<GeneticCloningSystem>();
            var record = cloning.Snapshot(diona, EntityUid.Invalid);
            var clone = cloning.Grow(record, server.ProtoMan.Index(record.Species), map.MapCoords);
            Assert.That(entMan.GetComponent<HumanoidAppearanceComponent>(clone).Height, Is.EqualTo(height).Within(0.0001f), "a clone kept the size of the crowd");
            Assert.That(entMan.GetComponent<WGCrowdComponent>(clone).Extras, Is.Empty);
            entMan.DeleteEntity(clone);

            crowds.SetPost(diona, 0, WGNymphPost.Branch);
            crowds.SetPost(diona, 1, WGNymphPost.Bark);
            Assert.That(entMan.GetComponent<HandsComponent>(diona).Count, Is.EqualTo(3));

            var blow = new DamageSpecifier();
            // A Diona takes four fifths of a cut, so five get past the bark.
            blow.DamageDict["Slash"] = 50;
            entMan.System<DamageableSystem>().TryChangeDamage(diona, blow, origin: attacker);
            Assert.That(entMan.GetComponent<DamageableComponent>(diona).TotalDamage.Float(), Is.LessThan(6f), "the bark let it through");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(diona.Comp!.Extras, Has.Count.EqualTo(2));
            var fallen = Spares(entMan);
            Assert.That(fallen, Has.Count.EqualTo(1));
            Assert.That(crowds.TakeIn(diona, fallen[0]), Is.False, "taken in while stunned");
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            var fallen = Spares(entMan);
            var tank = DionaTestKit.HangTank(entMan, fallen[0]);
            Assert.That(crowds.TakeIn(diona, fallen[0]), Is.True);
            Assert.That(entMan.Deleted(tank), Is.False, "took a gas tank in with it");
            crowds.SetPost(diona, diona.Comp!.Extras.Count - 1, WGNymphPost.Bark);
            Assert.That(diona.Comp!.Extras.Any(extra => extra.Post == WGNymphPost.Bark), Is.False, "broken bark was bark again at once");
            Assert.That(entMan.Deleted(fallen[0]), Is.True, "in two places");
            Assert.That(diona.Comp!.Extras, Has.Count.EqualTo(3));

            entMan.System<FlammableSystem>().AdjustFireStacks(diona, 2f, ignite: true);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(diona.Comp!.Extras, Is.Empty);
            Assert.That(Spares(entMan), Has.Count.EqualTo(3));
            Assert.That(entMan.GetComponent<HandsComponent>(diona).Count, Is.EqualTo(2));
            Assert.That(entMan.GetComponent<HumanoidAppearanceComponent>(diona).Height, Is.EqualTo(height).Within(0.0001f), "the size drifted");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A character joins with one nymph, once: not in a second body that round, and a clone has none.</summary>
    [Test]
    public async Task StartsTheShiftWithOne()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var station = entMan.Spawn(null, MapCoordinates.Nullspace);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Diona");
            var first = entMan.SpawnAttachedTo("MobDiona", map.GridCoords);
            var height = entMan.GetComponent<HumanoidAppearanceComponent>(first).Height;
            Assert.That(entMan.GetComponent<WGCrowdComponent>(first).Extras, Is.Empty, "any Diona has one, and not only who joins");
            Join(first, 1);
            Assert.That(entMan.GetComponent<WGCrowdComponent>(first).Extras, Has.Count.EqualTo(1));
            Assert.That(entMan.GetComponent<WGCrowdComponent>(first).Count, Is.EqualTo(1), "it slows nobody down");
            Assert.That(entMan.GetComponent<HumanoidAppearanceComponent>(first).Height, Is.EqualTo(height * 1.08f).Within(0.01f));

            var cloning = entMan.System<GeneticCloningSystem>();
            var record = cloning.Snapshot(first, EntityUid.Invalid);
            var clone = cloning.Grow(record, server.ProtoMan.Index(record.Species), map.MapCoords);
            Assert.That(entMan.GetComponent<WGCrowdComponent>(clone).Extras, Is.Empty);

            var second = entMan.SpawnAttachedTo("MobDiona", map.GridCoords);
            Join(second, 2);
            Assert.That(entMan.GetComponent<WGCrowdComponent>(second).Extras, Is.Empty, "joining again gives another");
            return;

            void Join(EntityUid mob, int order)
            {
                entMan.EventBus.RaiseLocalEvent(mob, new PlayerSpawnCompleteEvent(mob, pair.Player!, null, true, true, order, station, profile), true);
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NurseHoldsAndLetsGo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var nurses = entMan.System<WGNurseNymphSystem>();

        Entity<WGCrowdComponent> diona = default;
        EntityUid patient = default;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            diona = Place(entMan, map.Grid);
            patient = entMan.SpawnAttachedTo("MobHuman", DionaTestKit.At(map.Grid, 3, 2));
            DionaTestKit.Protect(entMan, patient);
            diona.Comp!.Extras.Add(new WGCrowdNymph());
            entMan.System<WGCrowdSystem>().SetPost(diona, 0, WGNymphPost.Nurse);
            Assert.That(nurses.TrySend(diona, patient), Is.False, "nursed someone who isn't bleeding");

            var arm = entMan.System<SharedBodySystem>().GetBodyChildrenOfType(patient, BodyPartType.Arm).First().Id;
            var cut = new DamageSpecifier();
            cut.DamageDict["Slash"] = 30;
            Assert.That(entMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(patient, arm, cut), Is.True);
            Assert.That(entMan.GetComponent<BloodstreamComponent>(patient).BleedAmount, Is.GreaterThan(0f), "the test needs a bleeding wound");
            Assert.That(nurses.TrySend(diona, patient), Is.True);
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGNursedComponent>(patient), Is.True);
            Assert.That(entMan.GetComponent<BloodstreamComponent>(patient).BleedAmount, Is.EqualTo(0f).Within(0.001f));
            Assert.That(diona.Comp!.Extras, Is.Empty);
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGNursedComponent>(patient), Is.False);
            Assert.That(entMan.GetComponent<BloodstreamComponent>(patient).BleedAmount, Is.GreaterThan(0f), "it closed the wound for good");
            Assert.That(diona.Comp!.Extras.Count + Spares(entMan).Count, Is.EqualTo(1), "the nurse was lost or doubled");
        });
        await pair.CleanReturnAsync();
    }

    private static List<EntityUid> Spares(IEntityManager entMan)
    {
        var spares = new List<EntityUid>();
        var query = entMan.EntityQueryEnumerator<WGSpareNymphComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            spares.Add(uid);
        }

        return spares;
    }

    private static Entity<WGCrowdComponent> Place(IEntityManager entMan, EntityUid grid)
    {
        var diona = entMan.SpawnAttachedTo("WGTestDionaCrowd", DionaTestKit.At(grid, 2, 2));
        DionaTestKit.Protect(entMan, diona);
        return (diona, entMan.GetComponent<WGCrowdComponent>(diona));
    }
}
