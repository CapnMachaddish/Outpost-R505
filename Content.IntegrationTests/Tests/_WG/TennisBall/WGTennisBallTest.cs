using System.Linq;
using System.Numerics;
using Content.Server._WG.Performance;
using Content.Server._WG.TennisBall;
using Content.Server.Nutrition.EntitySystems;
using Content.Server.Speech.Components;
using Content.Shared._WG.TennisBall;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.TennisBall;

/// <summary>
/// The tennis ball goes in the mouth, which is the mask slot, of crew and pets alike; there it muffles speech, blocks
/// eating and gives a chew action whose outcomes the odds decide (QOL 505).
/// </summary>
[TestFixture]
public sealed class WGTennisBallTest
{
    private const string Ball = "WGTennisBall";

    [Test]
    [TestCase("MobHuman")]
    [TestCase("MobVulpkanin")]
    [TestCase("MobCorgi")]
    public async Task FitsInTheMouth(string mob)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var inventory = server.System<InventorySystem>();
            var wearer = server.EntMan.SpawnAttachedTo(mob, map.GridCoords);
            var ball = server.EntMan.SpawnAttachedTo(Ball, map.GridCoords);

            Assert.That(inventory.TryEquip(wearer, ball, "mask", silent: true), $"{mob} should hold a tennis ball in its mouth.");
            Assert.That(inventory.TryGetSlotEntity(wearer, "mask", out var held) && held == ball);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Rolled into a wall, the ball comes back fast, as a tennis ball does, where an ordinary item barely rebounds.</summary>
    [Test]
    public async Task BouncesOffWallsLikeATennisBall()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        const float speed = 6f;

        EntityUid ball = default, item = default;
        var range = server.CfgMan.GetCVar(WGFarItemSleepCVars.Range);
        try
        {
            await server.WaitPost(() =>
            {
                // No player is near, and a check for that every few seconds would stop both of them mid-roll.
                server.CfgMan.SetCVar(WGFarItemSleepCVars.Range, 0f);
                var physics = server.System<SharedPhysicsSystem>();
                var origin = map.MapCoords;
                // Two lanes far apart, each with its own wall 1.5 tiles ahead.
                ball = server.EntMan.Spawn(Ball, origin.Offset(new Vector2(0f, 10f)));
                server.EntMan.Spawn("WallSolid", origin.Offset(new Vector2(1.5f, 10f)));
                item = server.EntMan.Spawn("Football", origin.Offset(new Vector2(0f, 20f)));
                server.EntMan.Spawn("WallSolid", origin.Offset(new Vector2(1.5f, 20f)));
                physics.SetLinearVelocity(ball, new Vector2(speed, 0f));
                physics.SetLinearVelocity(item, new Vector2(speed, 0f));
            });

            await server.WaitRunTicks(30);

            await server.WaitAssertion(() =>
            {
                var ballBack = -server.EntMan.GetComponent<PhysicsComponent>(ball).LinearVelocity.X;
                var itemBack = -server.EntMan.GetComponent<PhysicsComponent>(item).LinearVelocity.X;
                Assert.That(ballBack, Is.GreaterThan(speed * 0.5f), $"The ball should come back off the wall fast; it came back at {ballBack:0.00}.");
                Assert.That(ballBack, Is.GreaterThan(itemBack * 2f), $"The ball ({ballBack:0.00}) should rebound far harder than an ordinary item ({itemBack:0.00}).");
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGFarItemSleepCVars.Range, range));
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task InTheMouthMufflesBlocksEatingAndChews()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var inventory = server.System<InventorySystem>();
            var actions = server.System<SharedActionsSystem>();
            var wearer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var ball = entMan.SpawnAttachedTo(Ball, map.GridCoords);

            Assert.That(entMan.HasComponent<MumbleAccentComponent>(wearer), Is.False);
            Assert.That(server.System<FoodSystem>().IsMouthBlocked(wearer), Is.False);

            Assert.That(inventory.TryEquip(wearer, ball, "mask", silent: true));
            Assert.That(entMan.HasComponent<MumbleAccentComponent>(wearer), "A ball in the mouth should muffle speech.");
            Assert.That(server.System<FoodSystem>().IsMouthBlocked(wearer), "A ball in the mouth should stop eating.");
            Assert.That(actions.GetActions(wearer).Any(a => entMan.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID == "WGActionChewToy"),
                "A ball in the mouth should give the chew action.");

            Assert.That(inventory.TryUnequip(wearer, "mask", silent: true, force: true));
            Assert.That(entMan.HasComponent<MumbleAccentComponent>(wearer), Is.False, "Taking the ball out should end the muffling.");
            Assert.That(actions.GetActions(wearer).Any(a => entMan.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID == "WGActionChewToy"),
                Is.False, "Without the ball in the mouth there's nothing to chew.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChewOutcomesFollowTheOdds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var inventory = server.System<InventorySystem>();
            var roll = server.System<WGChewToyRollSystem>();
            var wearer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var ball = entMan.SpawnAttachedTo(Ball, map.GridCoords);
            var toy = entMan.GetComponent<WGChewToyComponent>(ball);
            Assert.That(inventory.TryEquip(wearer, ball, "mask", silent: true));
            Assert.That(toy.Squeak, "The ball should squeak by default.");

            // The default odds: 1% break, 2% drop, 2% bite, the rest a plain chew.
            var damage = entMan.GetComponent<DamageableComponent>(wearer);
            roll.Chew((ball, toy), wearer, 0.5f);
            Assert.That(inventory.TryGetSlotEntity(wearer, "mask", out var held) && held == ball, "A plain chew keeps the ball in.");
            Assert.That(damage.TotalDamage.Float(), Is.Zero, "A plain chew doesn't hurt.");

            roll.Chew((ball, toy), wearer, 0.04f);
            Assert.That(damage.TotalDamage.Float(), Is.GreaterThan(0), "Biting your tongue should hurt.");
            Assert.That(inventory.TryGetSlotEntity(wearer, "mask", out held) && held == ball, "A bitten tongue keeps the ball in.");

            roll.Chew((ball, toy), wearer, 0.02f);
            Assert.That(inventory.TryGetSlotEntity(wearer, "mask", out _), Is.False, "A drop should leave the mouth empty.");
            Assert.That(entMan.Deleted(ball), Is.False, "A dropped ball is still there.");

            Assert.That(inventory.TryEquip(wearer, ball, "mask", silent: true));
            roll.Chew((ball, toy), wearer, 0.005f);
            Assert.That(entMan.Deleted(ball) || entMan.IsQueuedForDeletion(ball), "A break should destroy the ball.");

            var other = entMan.SpawnAttachedTo(Ball, map.GridCoords);
            var otherToy = entMan.GetComponent<WGChewToyComponent>(other);
            server.System<WGChewToySystem>().ToggleSound((other, otherToy));
            Assert.That(otherToy.Squeak, Is.False, "The verb should switch the ball to the chew sound.");
        });

        await pair.CleanReturnAsync();
    }
}
