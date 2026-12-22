#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Shared.Atmos.Components;
using Content.Shared._WG.RMCCore.Actions;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Eye;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.Plasma;
using Content.Shared._WG.Xenonids.Psychic;
using Content.Shared._WG.Xenonids.Screech;
using Content.Shared._WG.Xenonids.SpitToggle;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>The queen and the command castes: hive queen registration, screech, spit toggle and the queen's eye.</summary>
[TestFixture]
public sealed class XenoQueenTest
{
    /// <summary>A queen spawned into a hive becomes the hive's queen.</summary>
    [Test]
    public async Task QueenBecomesHiveQueen()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var hives = entities.System<SharedXenoHiveSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var hive = entities.Spawn("CMXenoHive", MapCoordinates.Nullspace);
            var queen = entities.SpawnAttachedTo("CMXenoQueen", map.GridCoords);
            hives.SetHive(queen, hive);

            Assert.That(entities.HasComponent<XenoComponent>(queen), "A queen is a xeno.");
            Assert.That(entities.GetComponent<HiveComponent>(hive).CurrentQueen, Is.EqualTo(queen), "The queen should be the hive's queen.");
            Assert.That(entities.HasComponent<PressureImmunityComponent>(queen), "Pressure doesn't hurt the queen.");
            Assert.That(entities.GetComponent<MovedByPressureComponent>(queen).Enabled, Is.False, "Pressure doesn't throw the queen.");
            var king = entities.SpawnAttachedTo("RMCXenoKing", map.GridCoords);
            Assert.That(entities.HasComponent<PressureImmunityComponent>(king), "Pressure doesn't hurt the king.");
            Assert.That(entities.GetComponent<MovedByPressureComponent>(king).Enabled, Is.False, "Pressure doesn't throw the king.");
            var drone = entities.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            Assert.That(entities.HasComponent<PressureImmunityComponent>(drone), Is.False, "Other castes keep RMC's pressure rules.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The king, hivelord and carrier prototypes spawn as xenos.</summary>
    [Test]
    public async Task CommandCastesSpawn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            foreach (var id in new[] { "RMCXenoKing", "CMXenoHivelord", "CMXenoCarrier", "CMXenoHivelordDesigner", "RMCXenoCarrierEggsac" })
            {
                var ent = entities.SpawnAttachedTo(id, map.GridCoords);
                Assert.That(entities.HasComponent<XenoComponent>(ent), $"{id} should be a xeno.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The queen's Give Plasma has no range limit, so it reaches a sister across the hive (report 2509).</summary>
    [Test]
    public async Task QueenGivesPlasmaFromAfar()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var plasma = entities.System<XenoPlasmaSystem>();
        var map = await pair.CreateTestMap();

        EntityUid sister = default;
        await server.WaitAssertion(() =>
        {
            var queen = entities.SpawnAttachedTo("CMXenoQueen", map.GridCoords);
            sister = entities.SpawnAtPosition("CMXenoDrone", map.GridCoords.Offset(new Vector2(12, 0)));
            plasma.SetPlasma((sister, entities.GetComponent<XenoPlasmaComponent>(sister)), 0);

            var give = new XenoTransferPlasmaActionEvent
            {
                Performer = queen,
                Target = sister,
                Cost = 400,
                Amount = 0,
                TargetPercentage = 0.75f,
                Range = null,
            };
            entities.EventBus.RaiseLocalEvent(queen, give);
            Assert.That(give.Handled, "The queen should start giving plasma.");
        });

        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            var comp = entities.GetComponent<XenoPlasmaComponent>(sister);
            Assert.That(plasma.HasPlasma((sister, comp), comp.MaxPlasma * 0.75f), "The sister got no plasma.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A queen screeches, spends plasma, and toggles her spit between neurotoxin and acid.</summary>
    [Test]
    public async Task QueenScreechesAndTogglesSpit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var hives = entities.System<SharedXenoHiveSystem>();
        var map = await pair.CreateTestMap();

        EntityUid queen = default;
        await server.WaitPost(() =>
        {
            var hive = entities.Spawn("CMXenoHive", MapCoordinates.Nullspace);
            queen = entities.SpawnAttachedTo("CMXenoQueen", map.GridCoords);
            hives.SetHive(queen, hive);

            // Maturing normally grants these.
            entities.EnsureComponent<XenoScreechComponent>(queen);
            entities.EnsureComponent<XenoToggleSpitComponent>(queen);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var before = entities.GetComponent<XenoPlasmaComponent>(queen).Plasma;
            var screech = new XenoScreechActionEvent { Performer = queen };
            entities.EventBus.RaiseLocalEvent(queen, screech);
            Assert.That(screech.Handled, "The screech should go off.");
            Assert.That(entities.GetComponent<XenoPlasmaComponent>(queen).Plasma, Is.LessThan(before), "Screeching should spend plasma.");

            var toggle = new XenoSpitToggleActionEvent { Performer = queen };
            entities.EventBus.RaiseLocalEvent(queen, toggle);
            Assert.That(toggle.Handled, "Toggling the spit type should be handled.");
            Assert.That(entities.GetComponent<XenoToggleSpitComponent>(queen).UseAcid, Is.True);
        });

        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    /// <summary>An order typed by the queen goes out and is paid for; finding its action used to throw.</summary>
    [Test]
    public async Task QueenGivesPsychicOrder()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var hives = entities.System<SharedXenoHiveSystem>();
        var map = await pair.CreateTestMap();

        EntityUid queen = default, drone = default;
        await server.WaitPost(() =>
        {
            var hive = entities.Spawn("CMXenoHive", MapCoordinates.Nullspace);
            queen = entities.SpawnAttachedTo("CMXenoQueen", map.GridCoords);
            drone = entities.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            hives.SetHive(queen, hive);
            hives.SetHive(drone, hive);
            server.PlayerMan.SetAttachedEntity(pair.Player!, queen);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var plasma = entities.GetComponent<XenoPlasmaComponent>(queen);
            entities.System<XenoPlasmaSystem>().SetPlasma((queen, plasma), plasma.MaxPlasma);
            var before = plasma.Plasma;

            var action = entities.System<SharedRMCActionsSystem>().GetActionsWithEvent<XenoPsychicActionEvent>(queen).First();
            entities.EventBus.RaiseLocalEvent(queen,
                new XenoGiveOrderInputEvent(entities.GetNetEntity(action.Owner), entities.GetNetEntity(drone), "Hold the hive"));
            Assert.That(plasma.Plasma, Is.LessThan(before), "The order should go out and spend plasma.");

            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    /// <summary>The queen's eye action spawns an eye entity and a second use removes it.</summary>
    [Test]
    public async Task QueenEyeToggles()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var hives = entities.System<SharedXenoHiveSystem>();
        var map = await pair.CreateTestMap();

        EntityUid queen = default;
        await server.WaitPost(() =>
        {
            var hive = entities.Spawn("CMXenoHive", MapCoordinates.Nullspace);
            queen = entities.SpawnAttachedTo("CMXenoQueen", map.GridCoords);
            hives.SetHive(queen, hive);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var open = new QueenEyeActionEvent { Performer = queen };
            entities.EventBus.RaiseLocalEvent(queen, open);
            var eye = entities.GetComponent<QueenEyeActionComponent>(queen).Eye;
            Assert.That(eye, Is.Not.Null, "The eye should be spawned.");
            Assert.That(entities.HasComponent<QueenEyeComponent>(eye!.Value));

            var close = new QueenEyeActionEvent { Performer = queen };
            entities.EventBus.RaiseLocalEvent(queen, close);
            Assert.That(entities.GetComponent<QueenEyeActionComponent>(queen).Eye, Is.Null, "A second use should close the eye.");
        });

        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }
}
