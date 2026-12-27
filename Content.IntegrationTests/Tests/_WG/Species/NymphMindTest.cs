using System.Linq;
using Content.Server.Body.Systems;
using Content.Server.Species.Systems;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Species;

/// <summary>A Diona that comes apart leaves its player in the nymph its brain turns into.</summary>
[TestFixture]
[TestOf(typeof(NymphSystem))]
public sealed class NymphMindTest
{
    [Test]
    public async Task PlayerWakesUpAsTheNymph()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mind = default;

        await server.WaitPost(() =>
        {
            var diona = entMan.SpawnAttachedTo("MobDiona", map.GridCoords);
            var minds = entMan.System<SharedMindSystem>();
            mind = minds.CreateMind(server.PlayerMan.Sessions.First().UserId, "Stem");
            minds.TransferTo(mind, diona);
            entMan.System<BodySystem>().GibBody(diona, gibOrgans: true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var body = entMan.GetComponent<MindComponent>(mind).OwnedEntity;
            Assert.That(body, Is.Not.Null, "the player was left without a body");
            Assert.That(entMan.GetComponent<MetaDataComponent>(body!.Value).EntityPrototype?.ID, Is.EqualTo("OrganDionaNymphBrain"));
        });
        await pair.CleanReturnAsync();
    }
}
