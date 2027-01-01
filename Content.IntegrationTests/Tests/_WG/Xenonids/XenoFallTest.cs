#nullable enable
using Content.Shared._CE.ZLevels.Core.EntitySystems;
using Content.Shared._WG.Xenonids.Falls;
using Content.Shared.Movement.Components;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>A xenonid that fell from the level above crawls while it lies there, and isn't stunned (report 2523).</summary>
[TestFixture]
[TestOf(typeof(WGXenoFallSystem))]
public sealed class XenoFallTest
{
    [Test]
    public async Task FallenXenonidCrawls()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var standing = server.System<StandingStateSystem>();
        EntityUid xeno = default;
        var speed = 0f;

        await server.WaitAssertion(() =>
        {
            xeno = entities.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            speed = entities.GetComponent<MovementSpeedModifierComponent>(xeno).CurrentSprintSpeed;
            Assert.That(speed, Is.GreaterThan(0f));

            // A knockdown that no fall caused leaves it on its feet at its own speed, as before.
            server.System<SharedStunSystem>().TryKnockdown(xeno, TimeSpan.FromSeconds(0.5), true);
            Assert.That(standing.IsDown(xeno), Is.False);
            Assert.That(entities.GetComponent<MovementSpeedModifierComponent>(xeno).CurrentSprintSpeed, Is.EqualTo(speed).Within(0.01f));
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(standing.IsDown(xeno), Is.False);
            var hit = new CEZLevelHitEvent(5f);
            entities.EventBus.RaiseLocalEvent(xeno, ref hit);
            Assert.That(standing.IsDown(xeno), Is.True, "The fall didn't knock it down.");
            Assert.That(entities.HasComponent<StunnedComponent>(xeno), Is.False, "The fall stunned it.");
            Assert.That(entities.GetComponent<MovementSpeedModifierComponent>(xeno).CurrentSprintSpeed, Is.EqualTo(speed * 0.3f).Within(0.01f));
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(standing.IsDown(xeno), Is.False, "It never got up.");
            Assert.That(entities.HasComponent<WGXenoFallSlowComponent>(xeno), Is.False);
            Assert.That(entities.GetComponent<MovementSpeedModifierComponent>(xeno).CurrentSprintSpeed, Is.EqualTo(speed).Within(0.01f));
        });

        await pair.CleanReturnAsync();
    }
}
