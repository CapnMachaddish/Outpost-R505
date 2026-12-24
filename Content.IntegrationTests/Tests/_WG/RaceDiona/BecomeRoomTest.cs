#nullable enable
using System.Linq;
using Content.Server._WG.RaceDiona;
using Content.Server.Body.Systems;
using Content.Shared._WG.RaceDiona;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>A Diona's hands reach things its vines touch, and nobody, and it is itself again whichever way it ends.</summary>
[TestFixture]
[TestOf(typeof(WGRoomSystem))]
public sealed class BecomeRoomTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobDiona
  id: WGTestDionaRoom
  components:
  - type: WGRoomMaker
    interval: 0.05
    hurtWait: 0
";

    [Test]
    public async Task ReachesThingsAndNobody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var rooms = entMan.System<WGRoomSystem>();
        var interaction = entMan.System<SharedInteractionSystem>();
        var blood = entMan.System<BloodstreamSystem>();

        Entity<WGRoomMakerComponent> diona = default;
        EntityUid pen = default, human = default, hidden = default;
        var sap = 0f;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            var body = entMan.SpawnAttachedTo("WGTestDionaRoom", DionaTestKit.At(map.Grid, 1, 3));
            DionaTestKit.Protect(entMan, body);
            diona = (body, entMan.GetComponent<WGRoomMakerComponent>(body));
            pen = entMan.SpawnAttachedTo("Pen", DionaTestKit.At(map.Grid, 5, 3));
            human = entMan.SpawnAttachedTo("MobHuman", DionaTestKit.At(map.Grid, 4, 3));
            DionaTestKit.Protect(entMan, human);
            entMan.SpawnAttachedTo("WallSolid", DionaTestKit.At(map.Grid, 3, 4));
            hidden = entMan.SpawnAttachedTo("Pen", DionaTestKit.At(map.Grid, 5, 5));
            Assert.That(interaction.InRangeUnobstructed(diona.Owner, pen), Is.False);
            sap = blood.GetBloodLevelPercentage(diona);
            Assert.That(rooms.TrySpread(diona), Is.True);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            var tiles = entMan.GetComponent<WGRoomComponent>(diona).Tiles;
            Assert.That(tiles, Does.Contain(new Vector2i(5, 3)));
            Assert.That(tiles.All(tile => (tile - new Vector2i(1, 3)).LengthSquared <= 25), Is.True);
            Assert.That(blood.GetBloodLevelPercentage(diona), Is.LessThan(sap - 0.05f));

            Assert.That(interaction.InRangeUnobstructed(diona.Owner, pen), Is.True, "the vines touch it");
            Assert.That(interaction.InRangeUnobstructed(diona.Owner, human), Is.False, "reached a person");
            Assert.That(interaction.InRangeUnobstructed(human, diona.Owner, 1f), Is.False, "someone else reached along the vines");
            Assert.That(interaction.InRangeUnobstructed(diona.Owner, hidden), Is.False, "reached behind a wall");
            Assert.That(rooms.Pat((diona, entMan.GetComponent<WGRoomComponent>(diona)), human), Is.True);

            var combat = entMan.System<SharedCombatModeSystem>();
            combat.SetInCombatMode(diona, true);
            Assert.That(interaction.InRangeUnobstructed(diona.Owner, pen), Is.False, "fought through the vines");
            combat.SetInCombatMode(diona, false);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(diona, pen), Is.True);

            // One vine less is one point of harm, and no hit.
            var before = entMan.GetComponent<DamageableComponent>(diona).TotalDamage;
            entMan.DeleteEntity(diona.Comp!.Vines[new Vector2i(5, 3)]);
            Assert.That(entMan.GetComponent<DamageableComponent>(diona).TotalDamage, Is.GreaterThan(before));
            Assert.That(entMan.HasComponent<WGRoomComponent>(diona), Is.True);

            rooms.PullIn(diona);
            Assert.That(entMan.HasComponent<WGRoomComponent>(diona), Is.False);
            Assert.That(blood.GetBloodLevelPercentage(diona), Is.GreaterThan(sap - 0.02f), "didn't get its sap back");
            Assert.That(rooms.TrySpread(diona), Is.True);
        });
        await pair.RunSeconds(1);

        for (var i = 0; i < 3; i++)
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.HasComponent<WGRoomComponent>(diona), Is.True);
                var hurt = new DamageSpecifier();
                hurt.DamageDict["Blunt"] = 5;
                entMan.System<DamageableSystem>().TryChangeDamage(diona, hurt, ignoreResistances: true);
            });
            await pair.RunTicksSync(2);
        }

        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGRoomComponent>(diona), Is.False, "three hits didn't end it"));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(entMan.EntityQuery<WGRoomVineComponent>(true), Is.Empty));
        await pair.CleanReturnAsync();
    }

    /// <summary>A row of walls with a glass door, a windoor or a button in it: sight goes through glass, and vines and hands don't.</summary>
    [Test]
    [TestCase("AirlockGlass")]
    [TestCase("Windoor")]
    [TestCase("SignalButtonDirectional")]
    public async Task NothingGoesThroughAWall(string opening)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var interaction = entMan.System<SharedInteractionSystem>();
        var transform = entMan.System<SharedTransformSystem>();

        Entity<WGRoomMakerComponent> diona = default;
        EntityUid pen = default, near = default, far = default;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            for (var y = 0; y < 7; y++)
            {
                if (y != 3 || opening == "SignalButtonDirectional")
                    entMan.SpawnAttachedTo("WallSolid", DionaTestKit.At(map.Grid, 3, y));
            }

            // Its face, and the pane of a windoor, is to the south as it is made: this turns it to the Diona.
            near = entMan.SpawnAttachedTo(opening, DionaTestKit.At(map.Grid, 3, 3));
            if (opening != "AirlockGlass")
                transform.SetLocalRotation(near, Angle.FromDegrees(-90));
            if (opening == "SignalButtonDirectional")
            {
                far = entMan.SpawnAttachedTo(opening, DionaTestKit.At(map.Grid, 3, 3));
                transform.SetLocalRotation(far, Angle.FromDegrees(90));
            }

            pen = entMan.SpawnAttachedTo("Pen", DionaTestKit.At(map.Grid, 4, 3));
            var body = entMan.SpawnAttachedTo("WGTestDionaRoom", DionaTestKit.At(map.Grid, 1, 3));
            DionaTestKit.Protect(entMan, body);
            diona = (body, entMan.GetComponent<WGRoomMakerComponent>(body));
            Assert.That(entMan.System<WGRoomSystem>().TrySpread(diona), Is.True);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            var tiles = entMan.GetComponent<WGRoomComponent>(diona).Tiles;
            Assert.That(tiles, Does.Contain(new Vector2i(2, 3)), "didn't grow at all");
            Assert.That(tiles.All(tile => tile.X <= 3), Is.True, "grew through");
            Assert.That(tiles.Contains(new Vector2i(3, 3)), Is.EqualTo(opening != "Windoor"));
            Assert.That(interaction.InRangeUnobstructed(diona.Owner, pen), Is.False, "reached through");
            if (opening != "SignalButtonDirectional")
                return;

            Assert.That(interaction.InRangeUnobstructed(diona.Owner, near), Is.True, "can't press the button on its own side");
            Assert.That(interaction.InRangeUnobstructed(diona.Owner, far), Is.False, "pressed the button on the other side");
        });
        await pair.CleanReturnAsync();
    }
}
