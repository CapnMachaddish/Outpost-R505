#nullable enable
using System.Linq;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Ghost;

/// <summary>A ghost role on its way out isn't listed again when its body loses its mind, as in a body deleted in the same tick.</summary>
[TestFixture]
[TestOf(typeof(GhostRoleSystem))]
public sealed class GhostRoleRemovalTest
{
    [Test]
    public async Task RemovedRoleStaysOffTheListTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var roles = entMan.System<GhostRoleSystem>();
        var minds = entMan.System<SharedMindSystem>();

        EntityUid mouse = default;
        await server.WaitAssertion(() =>
        {
            mouse = entMan.SpawnAttachedTo("MobMouse", map.GridCoords);
            Assert.That(roles.GhostRoles.Any(role => role.Owner == mouse), Is.True, "Precondition: the mouse offers a ghost role.");

            minds.TransferTo(minds.CreateMind(null).Owner, mouse);
            entMan.RemoveComponentDeferred<GhostRoleComponent>(mouse);
            entMan.DeleteEntity(mouse);
            Assert.That(roles.GhostRoles.Any(role => role.Owner == mouse), Is.False, "The role of a deleted body is still listed.");
            Assert.DoesNotThrow(() => roles.GetGhostRoleCount());
            Assert.DoesNotThrow(() => roles.GetGhostRolesInfo(null));
        });

        await pair.CleanReturnAsync();
    }
}
