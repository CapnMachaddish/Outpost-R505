#nullable enable
using System.Numerics;
using Content.Server._WG.Xenonids.HiveTeam;
using Content.Shared._WG.RMCCore.Projectiles.Reflect;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>Xenos are a team antagonist (reports 1907, 1919), and reflective resin bounces beams (report 1895).</summary>
[TestFixture]
public sealed class XenoAlignmentTest
{
    /// <summary>A mind put in a xeno body gets the team antagonist role, even after a neutral ghost role.</summary>
    [Test]
    public async Task XenoMindIsTeamAntagonist()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mind = default;

        await server.WaitPost(() =>
        {
            var minds = server.System<SharedMindSystem>();
            var drone = em.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            mind = minds.CreateMind(null, "Test Xeno").Owner;
            minds.TransferTo(mind, drone);
            // A ghost role adds its own roles right after the transfer.
            server.System<SharedRoleSystem>().MindAddRole(mind, "MindRoleGhostRoleNeutral", silent: true);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var mindComp = em.GetComponent<MindComponent>(mind);
            Assert.That(server.System<WGXenoAlignmentSystem>().HasXenoRole(mindComp), Is.True);
            Assert.That(mindComp.RoleType.Id, Is.EqualTo("TeamAntagonist"), "The team role is the mind's role type.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A sure reflection turns a beam back the way it came, within the spread.</summary>
    [Test]
    public async Task ReflectiveResinTurnsBeamsBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var wall = server.EntMan.SpawnAttachedTo(null, map.GridCoords);
            var reflect = server.System<RMCReflectSystem>();
            Assert.That(reflect.TryReflectDirection(wall, Angle.FromDegrees(60), 1f, new Vector2(1f, 0f), out var back), Is.True);
            Assert.That(back.X, Is.LessThan(-0.8f), "The beam goes back toward the shooter.");
            Assert.That(reflect.TryReflectDirection(wall, Angle.FromDegrees(60), 0f, new Vector2(1f, 0f), out _), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
