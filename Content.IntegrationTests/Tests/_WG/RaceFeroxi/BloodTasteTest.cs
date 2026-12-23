#nullable enable
using System.Numerics;
using Content.Server._WG.Liquids;
using Content.Server._WG.RaceFeroxi.BloodTaste;
using Content.Shared.Stealth.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceFeroxi;

/// <summary>A shark tastes fresh blood in its own sea, but not its own, a hidden body's, or any that is too far or too old.</summary>
[TestFixture]
[TestOf(typeof(WGBloodTasteSystem))]
public sealed class BloodTasteTest
{
    [Test]
    public async Task TastesBloodInReachForAWhile()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var tastes = entMan.System<WGBloodTasteSystem>();
        var sea = entMan.System<WGSeaSpillSystem>();
        Entity<WGBloodTasterComponent> shark = default;

        await server.WaitAssertion(() =>
        {
            FeroxiTestSea.Lay(pair, map);
            var uid = FeroxiTestSea.SpawnAt(pair, map, "MobFeroxi", 0);
            shark = (uid, entMan.GetComponent<WGBloodTasterComponent>(uid));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(shark.Comp!.ActionEntity, Is.Not.Null, "swimming in the sea gave no action");
            var here = entMan.GetComponent<TransformComponent>(shark).LocalPosition;

            sea.Bleed(map.Grid, here, Color.Red, 2f);
            Assert.That(tastes.Find(shark), Is.Null, "it tastes its own blood");

            sea.Bleed(map.Grid, here + new Vector2(22f, 0f), Color.Red, 2f);
            Assert.That(tastes.Find(shark), Is.Null, "it tastes blood out of reach");

            sea.Bleed(map.Grid, here + new Vector2(10f, 0f), Color.Red, 2f);
            var found = tastes.Find(shark);
            Assert.That(found, Is.Not.Null);
            Assert.That(tastes.Describe(shark, found!.Value), Does.Contain("east").And.Contain("some way off").And.Contain("fresh"));

            Assert.That(tastes.TryTaste(shark), Is.True);
            Assert.That(tastes.TryTaste(shark), Is.False, "it tastes twice in a row");
        });
        await pair.RunSeconds(31);

        await server.WaitAssertion(() => Assert.That(tastes.Find(shark), Is.Null, "the blood never washed away"));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HiddenBodiesLeaveNoTrace()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            FeroxiTestSea.Lay(pair, map);
            var uid = FeroxiTestSea.SpawnAt(pair, map, "MobFeroxi", 0);
            var shark = (uid, entMan.GetComponent<WGBloodTasterComponent>(uid));
            var hidden = FeroxiTestSea.SpawnAt(pair, map, "MobHuman", 8);
            var plain = FeroxiTestSea.SpawnAt(pair, map, "MobHuman", -8);
            entMan.EnsureComponent<StealthComponent>(hidden);

            var tastes = entMan.System<WGBloodTasteSystem>();
            var sea = entMan.System<WGSeaSpillSystem>();
            sea.Bleed(map.Grid, entMan.GetComponent<TransformComponent>(hidden).LocalPosition, Color.Red, 2f);
            Assert.That(tastes.Find(shark), Is.Null, "it found someone under a cloak");

            sea.Bleed(map.Grid, entMan.GetComponent<TransformComponent>(plain).LocalPosition, Color.Red, 2f);
            Assert.That(tastes.Find(shark)?.Offset.X, Is.EqualTo(-8f).Within(0.5f));

            entMan.EnsureComponent<StealthComponent>(plain);
            Assert.That(tastes.Find(shark), Is.Null, "it found someone who bled first and hid after");

            // Someone who wasn't there when the blood got in, but hides beside it now.
            var alone = entMan.GetComponent<TransformComponent>(uid).LocalPosition + new Vector2(0f, 3f);
            sea.Bleed(map.Grid, alone, Color.Red, 2f);
            Assert.That(tastes.Find(shark), Is.Not.Null);
            var late = FeroxiTestSea.SpawnAt(pair, map, "MobHuman", 0, 3);
            Assert.That(tastes.Find(shark), Is.Not.Null, "someone in plain sight hid the blood");
            entMan.EnsureComponent<StealthComponent>(late);
            Assert.That(tastes.Find(shark), Is.Null, "it points at someone who hides beside the blood");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NeedsTheSea()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        Entity<WGBloodTasterComponent> shark = default;

        await server.WaitAssertion(() =>
        {
            FeroxiTestSea.Lay(pair, map, "WGSeaShallows");
            var uid = FeroxiTestSea.SpawnAt(pair, map, "MobFeroxi", 0);
            shark = (uid, entMan.GetComponent<WGBloodTasterComponent>(uid));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(shark.Comp!.ActionEntity, Is.Null, "wading gave the action");
            Assert.That(entMan.System<WGBloodTasteSystem>().TryTaste(shark), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
