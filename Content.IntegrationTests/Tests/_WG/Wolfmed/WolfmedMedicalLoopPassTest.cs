using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Body.Components;
using Content.Shared._Onyx.Body.Systems;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.EntityEffects;
using Content.Shared.Body.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Research.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>
/// The medical loop pass: organs mend under cryoxadone and, when only lightly damaged, by themselves; the paddles refuse
/// a destroyed heart and each failed shock makes the next likelier; the biofabricator grows Avali organs.
/// </summary>
[TestFixture]
public sealed class WolfmedMedicalLoopPassTest : WolfmedGameTest
{
    private static readonly ProtoId<LatheRecipePackPrototype> Biofab = "MedicalSynthLimbsStatic";
    private static readonly EntProtoId AvaliHeart = "WGBioSynthAvaliHeart";

    private Entity<WolfmedOrganComponent> Organ(IEntityManager entities, EntityUid body, string prototype)
    {
        var id = entities.System<SharedBodySystem>().GetBodyOrgans(body)
            .Single(organ => entities.GetComponent<MetaDataComponent>(organ.Id).EntityPrototype?.ID == prototype).Id;
        return (id, entities.GetComponent<WolfmedOrganComponent>(id));
    }

    [Test]
    public async Task CryoMendsWorkingOrgansButNotTheBrainTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var organs = entities.System<OrganHealthSystem>();
            var body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var heart = Organ(entities, body, "OrganHumanHeart");
            var brain = Organ(entities, body, "OrganHumanBrain");
            organs.SetHealth(heart, FixedPoint2.New(5));
            organs.SetHealth(brain, FixedPoint2.New(10));

            var mend = new WolfmedMendOrgansEvent(FixedPoint2.New(1));
            entities.EventBus.RaiseLocalEvent(body, ref mend);

            Assert.Multiple(() =>
            {
                Assert.That(heart.Comp.Health, Is.EqualTo(FixedPoint2.New(6)), "a badly damaged heart was not mended.");
                Assert.That(brain.Comp.Health, Is.EqualTo(FixedPoint2.New(10)), "the brain was mended past Mannitol.");
            });
        });
    }

    [Test]
    public async Task LightlyDamagedOrgansRecoverByThemselvesTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();
        await OverrideCVar(Side.Server, WolfmedCVars.OrganRecoveryRate, 0.1f);

        Entity<WolfmedOrganComponent> heart = default, liver = default;
        await server.WaitAssertion(() =>
        {
            var organs = entities.System<OrganHealthSystem>();
            var body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            heart = Organ(entities, body, "OrganHumanHeart");
            liver = Organ(entities, body, "OrganHumanLiver");
            organs.SetHealth(heart, heart.Comp.MaxHealth * 0.8f);
            organs.SetHealth(liver, liver.Comp.MaxHealth * 0.2f);
        });

        FixedPoint2 heartBefore = default, liverBefore = default;
        await server.WaitPost(() => (heartBefore, liverBefore) = (heart.Comp.Health, liver.Comp.Health));
        await RunSeconds(11);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(heart.Comp.Health, Is.GreaterThan(heartBefore), "a lightly bruised heart did not recover.");
                Assert.That(liver.Comp.Health, Is.EqualTo(liverBefore), "a badly damaged liver healed with no treatment.");
            });
        });
    }

    [Test]
    public async Task DestroyedHeartIsRefusedTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var heart = Organ(entities, body, "OrganHumanHeart");
            entities.System<OrganHealthSystem>().SetHealth(heart, FixedPoint2.Zero);
            Assert.That(entities.System<WolfmedRevivalSystem>().GetRefusal(body), Is.EqualTo(WolfmedRevivalSystem.NoHeart),
                "the paddles would shock a heart that stops again at once.");
        });
    }

    [Test]
    public async Task FailedShocksRaiseTheNextChanceTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();
        await OverrideCVar(Side.Server, WolfmedCVars.DefibStreakBonus, 0.12f);

        await server.WaitAssertion(() =>
        {
            var revival = entities.System<WolfmedRevivalSystem>();
            var life = entities.System<WolfmedLifeSystem>();
            var body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            life.StartArrest(body, "heart", atOnce: true);
            life.SetOxygenation(body, 0f);
            var first = revival.GetChance(body);

            revival.ForcedRoll = 0.999f;
            try
            {
                Assert.That(revival.TryDefibrillate(body, out var line), Is.False);
                Assert.That(line, Is.EqualTo(WolfmedRevivalSystem.NoResponse));
                Assert.That(revival.TryDefibrillate(body, out _), Is.False);
            }
            finally
            {
                revival.ForcedRoll = null;
            }

            Assert.That(revival.GetChance(body), Is.EqualTo(first + 0.24f).Within(0.001f),
                "two failed shocks did not raise the next one's chance.");
        });
    }

    [Test]
    public async Task BiofabricatorGrowsAvaliOrgansTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();

        await server.WaitAssertion(() =>
        {
            var protos = server.ProtoMan;
            var factory = server.EntMan.ComponentFactory;
            var pack = protos.Index(Biofab).Recipes;
            Assert.That(pack, Does.Contain(new ProtoId<LatheRecipePrototype>("WGSynthAvaliHeart")));
            Assert.That(pack, Does.Contain(new ProtoId<LatheRecipePrototype>("WGSynthAvaliLungs")));

            Assert.That(protos.Index(AvaliHeart)
                .TryGetComponent<MetabolizerComponent>(out var heart, factory), Is.True);
            Assert.That(heart!.MetabolizerTypes!.Select(type => type.Id), Does.Contain("Avali"),
                "a grown Avali heart does not metabolise as an Avali.");
        });
    }
}
