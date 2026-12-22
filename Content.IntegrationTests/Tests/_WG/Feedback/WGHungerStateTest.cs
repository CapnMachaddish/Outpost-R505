#nullable enable
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>
/// The client gets the hunger the server set, not only the time it was set at, so both work out the same starving
/// slowdown (report 2627).
/// </summary>
[TestFixture]
[TestOf(typeof(HungerSystem))]
public sealed class WGHungerStateTest
{
    [Test]
    public async Task ClientSeesStarvation()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid body = default;

        await server.WaitPost(() =>
        {
            body = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
        });
        await pair.RunTicksSync(30);

        await server.WaitPost(() => server.EntMan.System<HungerSystem>().SetHunger(body, 30f));
        await pair.RunTicksSync(30);

        await pair.Client.WaitAssertion(() =>
        {
            var hunger = pair.Client.EntMan.GetComponent<HungerComponent>(pair.ToClientUid(body));
            Assert.Multiple(() =>
            {
                Assert.That(hunger.LastAuthoritativeHungerValue, Is.EqualTo(30f).Within(1f));
                Assert.That(hunger.CurrentThreshold, Is.EqualTo(HungerThreshold.Starving));
            });
        });

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }
}
