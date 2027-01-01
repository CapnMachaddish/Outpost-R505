#nullable enable
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>The server sends a body's thirst threshold and decay rate when they change, not only its thirst.</summary>
[TestFixture]
[TestOf(typeof(ThirstSystem))]
public sealed class WGThirstStateTest
{
    [Test]
    public async Task ClientGetsThirstThreshold()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid body = default;

        // A predicting client works the threshold out for itself, which would hide one that was never sent.
        await client.WaitPost(() => client.CfgMan.SetCVar(CVars.NetPredict, false));
        await server.WaitPost(() =>
        {
            body = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
        });
        await pair.RunTicksSync(30);

        await server.WaitPost(() =>
        {
            var thirst = server.EntMan.GetComponent<ThirstComponent>(body);
            server.EntMan.System<ThirstSystem>().SetThirst(body, thirst, 100f);
        });
        await pair.RunSeconds(3);

        var expected = server.EntMan.GetComponent<ThirstComponent>(body);
        var got = client.EntMan.GetComponent<ThirstComponent>(pair.ToClientUid(body));
        Assert.Multiple(() =>
        {
            Assert.That(expected.CurrentThirstThreshold, Is.EqualTo(ThirstThreshold.Parched));
            Assert.That(got.CurrentThirstThreshold, Is.EqualTo(ThirstThreshold.Parched));
            Assert.That(got.LastThirstThreshold, Is.EqualTo(ThirstThreshold.Parched));
            Assert.That(got.ActualDecayRate, Is.EqualTo(expected.ActualDecayRate));
        });

        await client.WaitPost(() => client.CfgMan.SetCVar(CVars.NetPredict, true));
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }
}
