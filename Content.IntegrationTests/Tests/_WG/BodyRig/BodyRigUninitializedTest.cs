using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>A custom body is asked about before it is initialized, as a client does while it applies the state of one entering view.</summary>
[TestFixture]
[TestOf(typeof(SharedBodySystem))]
public sealed class BodyRigUninitializedTest
{
    /// <summary>The hand of a body whose root container doesn't exist yet is no part, rather than an exception.</summary>
    [Test]
    public async Task HandOfUninitializedBody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var uid = entMan.CreateEntityUninitialized("MobHuman");
            entMan.GetComponent<HumanoidAppearanceComponent>(uid).BodyRig = "uninitialized";
            Assert.That(entMan.GetComponent<BodyComponent>(uid).RootContainer, Is.Null);

            EntityUid? part = default;
            Assert.DoesNotThrow(() => part = server.System<SharedBodySystem>().WgPartOf(uid, "body_part_slot_right_hand"));
            Assert.That(part, Is.Null);
            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }
}
