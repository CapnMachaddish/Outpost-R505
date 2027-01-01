#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Warmth;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Spreader;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>The shortcuts body upkeep takes give what the long way round gives.</summary>
[TestFixture]
[TestOf(typeof(PainSystem))]
[TestOf(typeof(WGWarmthSystem))]
public sealed class WGBodyUpkeepTest
{
    /// <summary>The kept organ list follows an organ taken out, one put back and a limb coming off.</summary>
    [Test]
    public async Task KeptOrgansFollowTheBody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var bodies = server.System<SharedBodySystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var body = entMan.GetComponent<BodyComponent>(human);
            AssertSame("A new body");

            var (heart, organ) = bodies.GetBodyOrgans(human, body).First(o => entMan.HasComponent<HeartComponent>(o.Id));
            var chest = entMan.GetComponent<TransformComponent>(heart).ParentUid;
            Assert.That(bodies.RemoveOrgan(heart), Is.True);
            Assert.That(bodies.WGKeptOrgans((human, body)).Any(o => o.Owner == heart), Is.False, "The list still holds a heart that was taken out.");
            AssertSame("A body without its heart");

            Assert.That(bodies.InsertOrgan(chest, heart, organ.SlotId), Is.True);
            Assert.That(bodies.WGKeptOrgans((human, body)).Any(o => o.Owner == heart), Is.True, "The list lacks a heart that was put back.");

            var head = bodies.GetBodyChildren(human, body).First(p => p.Component.PartType == BodyPartType.Head).Id;
            entMan.DeleteEntity(head);
            AssertSame("A body without its head");
            entMan.DeleteEntity(human);

            void AssertSame(string what) =>
                Assert.That(bodies.WGKeptOrgans((human, body)).Select(o => o.Owner),
                    Is.EquivalentTo(bodies.GetBodyOrgans(human, body).Select(o => o.Id)), $"{what} has another list than its parts hold.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Parts that recover together each shed what they did one by one, and the body follows them.</summary>
    [Test]
    public async Task PartsRecoverTogetherAtTheSamePace()
    {
        const int seconds = 5;
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var pains = server.System<PainSystem>();
        var map = await pair.CreateTestMap();
        var before = cfg.GetCVar(WolfmedCVars.PainLooseRecovery);
        EntityUid human = default;
        PainComponent[] parts = [];
        var start = new float[2];

        await server.WaitPost(() =>
        {
            cfg.SetCVar(WolfmedCVars.PainLooseRecovery, 3f);
            human = entMan.SpawnAttachedTo("WGBodyUpkeepPatient", map.GridCoords);
            var chosen = server.System<SharedBodySystem>().GetBodyChildren(human)
                .Where(p => p.Component.PartType is BodyPartType.Torso or BodyPartType.Head).ToArray();
            parts = chosen.Select(p => entMan.EnsureComponent<PainComponent>(p.Id)).ToArray();
            foreach (var part in chosen)
            {
                pains.SetPain(part.Id, FixedPoint2.New(30));
            }
        });

        Assert.That(parts, Has.Length.EqualTo(2));
        await server.WaitRunTicks(pair.SecondsToTicks(1) + 1);
        await server.WaitPost(() =>
        {
            for (var i = 0; i < parts.Length; i++)
                start[i] = parts[i].Value.Float();
        });

        await server.WaitRunTicks(seconds * server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < parts.Length; i++)
                Assert.That(start[i] - parts[i].Value.Float(), Is.EqualTo(seconds * 3f).Within(0.1f), "A part's pain faded at another pace.");

            var combined = server.System<WolfmedBodyPainSystem>().Combine(parts.Select(p => p.Value.Float()).ToList());
            Assert.That(entMan.GetComponent<PainComponent>(human).Value.Float(), Is.EqualTo(combined).Within(0.02f),
                "The body's pain did not follow its parts.");

            cfg.SetCVar(WolfmedCVars.PainLooseRecovery, before);
            entMan.DeleteEntity(human);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A fire reaches a body on its grid or on another one, moved grid or not, and none out of its radius.</summary>
    [Test]
    public async Task FiresAreFoundAcrossGrids()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var warmth = server.System<WGWarmthSystem>();
        var transform = server.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            // The fire needs a floor of its own: off the grid's one tile it would hang in space and stay behind.
            server.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            var middle = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            var onGrid = entMan.SpawnAttachedTo(null, middle);
            var inSpace = entMan.Spawn(null, new MapCoordinates(transform.ToMapCoordinates(middle).Position + new Vector2(0f, 1.5f), map.MapId));
            var far = entMan.SpawnAttachedTo(null, middle.Offset(new Vector2(20f, 0f)));
            Assert.That(Near(onGrid), Is.False, "There is no fire yet.");

            // Made after the list of this second: it has to be found at once all the same.
            var fire = entMan.SpawnAttachedTo("WGBodyUpkeepFire", middle.Offset(new Vector2(1f, 0f)));
            Assert.That(entMan.GetComponent<TransformComponent>(fire).GridUid, Is.EqualTo(map.Grid.Owner), "The fire is not on the grid.");
            Assert.That(Near(onGrid), Is.True, "The fire a metre away was missed.");
            Assert.That(Near(inSpace), Is.True, "The fire on the grid next to the body was missed.");
            Assert.That(Near(far), Is.False, "A fire 19 m away warmed the body.");

            // The body and the fire move and turn as one, within the second their list holds.
            transform.SetWorldPosition(map.Grid.Owner, new Vector2(300f, 300f));
            transform.SetWorldRotation(map.Grid.Owner, Angle.FromDegrees(90));
            Assert.That(Near(onGrid), Is.True, "The fire was lost when its grid moved.");
            Assert.That(Near(inSpace), Is.False, "The fire left with its grid.");

            entMan.DeleteEntity(fire);
            Assert.That(Near(onGrid), Is.False, "A deleted fire still warmed the body.");
        });

        await pair.CleanReturnAsync();
        return;

        bool Near(EntityUid uid) => warmth.NearFire(entMan.GetComponent<TransformComponent>(uid));
    }

    /// <summary>An overflowing puddle with nowhere to go stops trying and keeps what it holds.</summary>
    [Test]
    public async Task EnclosedPuddleGoesToSleep()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var puddles = server.System<PuddleSystem>();
        EntityUid puddle = default;

        await server.WaitAssertion(() =>
        {
            Assert.That(puddles.TrySpillAt(map.GridCoords, new Solution("Blood", FixedPoint2.New(100)), out puddle), Is.True);
            Assert.That(entMan.HasComponent<ActiveEdgeSpreaderComponent>(puddle), Is.True, "The puddle did not overflow.");
        });

        await server.WaitRunTicks(pair.SecondsToTicks(3));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ActiveEdgeSpreaderComponent>(puddle), Is.False, "A puddle with nowhere to go kept trying to spread.");
            Assert.That(puddles.CurrentVolume(puddle).Float(), Is.EqualTo(100f).Within(1f), "The puddle lost some of what it holds.");
            entMan.DeleteEntity(puddle);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The same puddle flows on once a floor is laid beside it.</summary>
    [Test]
    public async Task NewFloorWakesAnEnclosedPuddle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var puddles = server.System<PuddleSystem>();
        EntityUid puddle = default;

        await server.WaitAssertion(() =>
            Assert.That(puddles.TrySpillAt(map.GridCoords, new Solution("Blood", FixedPoint2.New(100)), out puddle), Is.True));
        await server.WaitRunTicks(pair.SecondsToTicks(3));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ActiveEdgeSpreaderComponent>(puddle), Is.False, "The puddle does not sleep, so the test proves nothing.");
            maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            Assert.That(entMan.HasComponent<ActiveEdgeSpreaderComponent>(puddle), Is.True, "A floor laid beside the puddle did not wake it.");
        });

        await server.WaitRunTicks(pair.SecondsToTicks(3));
        await server.WaitAssertion(() =>
        {
            Assert.That(puddles.TryGetPuddle(maps.GetTileRef(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0)), out _), Is.True,
                "The puddle did not flow onto the new floor.");
            Assert.That(puddles.CurrentVolume(puddle).Float(), Is.LessThan(99f));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A dry drain draws in a puddle that lies on another grid within its reach, turned or not.</summary>
    [Test]
    public async Task DrainReachesAPuddleOnAnotherGrid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var puddles = server.System<PuddleSystem>();
        var transform = server.System<SharedTransformSystem>();
        EntityUid near = default, far = default;

        await server.WaitAssertion(() =>
        {
            entMan.SpawnAttachedTo("FloorDrain", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            near = Spill(new Vector2(1.6f, 1f));
            far = Spill(new Vector2(30f, 0f));
        });

        // A second for the drain's first look and five more in case that came before the puddles were noted.
        await server.WaitRunTicks(pair.SecondsToTicks(10));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(near) || puddles.CurrentVolume(near) < FixedPoint2.New(15), Is.True, "The drain left the puddle on the next grid.");
            Assert.That(entMan.Deleted(far), Is.False, "A puddle far off is gone.");
            Assert.That(puddles.CurrentVolume(far).Float(), Is.EqualTo(15f).Within(0.5f));
        });

        await pair.CleanReturnAsync();
        return;

        EntityUid Spill(Vector2 offset)
        {
            var grid = maps.CreateGridEntity(map.MapId);
            transform.SetWorldPosition(grid.Owner, transform.GetWorldPosition(map.Grid.Owner) + offset);
            transform.SetWorldRotation(grid.Owner, Angle.FromDegrees(30));
            maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, map.Tile.Tile);
            Assert.That(puddles.TrySpillAt(new EntityCoordinates(grid.Owner, 0.5f, 0.5f), new Solution("Blood", FixedPoint2.New(15)), out var puddle), Is.True);
            return puddle;
        }
    }

    /// <summary>A hurting head that is on each of two bodies as its turn comes up still recovers once a second.</summary>
    [Test]
    public async Task APartThatChangesBodiesRecoversOnce()
    {
        const int seconds = 5;
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var bodies = server.System<SharedBodySystem>();
        var pains = server.System<PainSystem>();
        var map = await pair.CreateTestMap();
        var before = cfg.GetCVar(WolfmedCVars.PainLooseRecovery);
        var rate = (int) server.Timing.TickRate;
        EntityUid head = default;
        PainComponent pain = default!;
        var patients = new EntityUid[2];
        var chests = new EntityUid[2];
        var on = 0;

        await server.WaitAssertion(() =>
        {
            cfg.SetCVar(WolfmedCVars.PainLooseRecovery, 3f);
            patients[0] = entMan.SpawnAttachedTo("WGBodyUpkeepPatient", map.GridCoords);

            // Their turns have to lie well apart for the head to be moved between them.
            for (var i = 0; i < 60; i++)
            {
                patients[1] = entMan.SpawnAttachedTo("WGBodyUpkeepPatient", map.GridCoords);
                var apart = Until(patients[0], (uint) patients[1].Id);
                if (apart > rate / 4 && apart < rate * 3 / 4)
                    break;

                entMan.DeleteEntity(patients[1]);
                patients[1] = default;
            }

            Assert.That(patients[1].IsValid(), Is.True, "No second body with a turn of its own.");
            for (var i = 0; i < 2; i++)
            {
                chests[i] = Part(patients[i], BodyPartType.Torso);
                pains.SetPain(chests[i], FixedPoint2.New(60));
            }

            entMan.DeleteEntity(Part(patients[1], BodyPartType.Head));
            head = Part(patients[0], BodyPartType.Head);
            pain = entMan.EnsureComponent<PainComponent>(head);
            pains.SetPain((head, pain), FixedPoint2.New(60));
            Assert.That(pains.SuppressPain((head, pain), "WGBodyUpkeep", 30, TimeSpan.FromSeconds(30)), Is.True);
        });

        await Run(rate + rate / 2);
        float value = 0f, relief = 0f;
        await server.WaitPost(() => (value, relief) = (pain.Value.Float(), pain.Suppression.Float()));
        await Run(rate * seconds);
        await server.WaitAssertion(() =>
        {
            Assert.That(value - pain.Value.Float(), Is.EqualTo(seconds * 3f).Within(0.1f), "The head recovered on both bodies' turns.");
            Assert.That(relief - pain.Suppression.Float(), Is.EqualTo(seconds).Within(0.1f), "Its pain relief wore off on both bodies' turns.");
            cfg.SetCVar(WolfmedCVars.PainLooseRecovery, before);
        });

        await pair.CleanReturnAsync();
        return;

        EntityUid Part(EntityUid body, BodyPartType type) =>
            bodies.GetBodyChildren(body).First(p => p.Component.PartType == type).Id;

        // Ticks from a moment of the second until a body's turn.
        int Until(EntityUid body, uint moment) => (int) (((uint) body.Id % rate + rate - moment % rate) % rate);

        // Puts the head on whichever body is up next, well before its turn.
        async Task Run(int ticks)
        {
            for (var i = 0; i < ticks; i++)
            {
                await server.WaitAssertion(() =>
                {
                    var now = server.Timing.CurTick.Value;
                    var next = Until(patients[0], now) < Until(patients[1], now) ? 0 : 1;
                    if (next == on || Until(patients[next], now) < 3)
                        return;

                    Assert.That(bodies.WgMovePart(head, chests[next], "head"), Is.True, "The head would not move.");
                    on = next;
                });
                await server.WaitRunTicks(1);
            }
        }
    }

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGBodyUpkeepFire
  components:
  - type: EntityRadiusHeater
    radius: 3

- type: body
  id: WGBodyUpkeepGraph
  name: ""upkeep patient""
  root: torso
  slots:
    torso:
      part: TorsoHuman
      connections:
      - head
    head:
      part: HeadHuman

# Has neither lungs nor skin to lose to the test map's vacuum, so nothing adds pain.
- type: entity
  id: WGBodyUpkeepPatient
  parent: InventoryBase
  components:
  - type: Body
    prototype: WGBodyUpkeepGraph
  - type: Damageable
    damageContainer: Biological
  - type: MobState
  - type: WoundHost
";
}
