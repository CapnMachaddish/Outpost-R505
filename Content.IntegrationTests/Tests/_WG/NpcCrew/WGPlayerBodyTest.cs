using Content.Server._WG.NpcCrew;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

/// <summary>
/// Only bodies that still hold a player's mind count for the crew monitor: a played body and one whose player watches as
/// a ghost do; an NPC and a body its player left for good do not (#626).
/// </summary>
[TestFixture]
[TestOf(typeof(WGPlayerBodySystem))]
public sealed class WGPlayerBodyTest
{
    [Test]
    public async Task OnlyBodiesWithAPlayerCount()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var minds = entMan.System<SharedMindSystem>();
        var map = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        var played = EntityUid.Invalid;
        var npc = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            minds.WipeMind(session.ContentData()?.Mind);
            played = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            npc = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, played);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(WGPlayerBodySystem.IsPlayerBody(entMan, played), "A played body should count.");
            Assert.That(WGPlayerBodySystem.IsPlayerBody(entMan, npc), Is.False, "A body no one has played shouldn't count.");
        });

        // Watching as a ghost leaves the mind in the body, as a dead player's would be.
        await server.WaitPost(() =>
        {
            var ghost = entMan.SpawnAttachedTo("MobObserver", map.GridCoords);
            minds.Visit(session.ContentData()!.Mind!.Value, ghost);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
            Assert.That(WGPlayerBodySystem.IsPlayerBody(entMan, played), "A body whose player watches as a ghost should count."));

        // A respawn wipes the mind: the old body is no longer anyone's.
        await server.WaitPost(() => minds.WipeMind(session.ContentData()?.Mind));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
            Assert.That(WGPlayerBodySystem.IsPlayerBody(entMan, played), Is.False, "A body its player left for good shouldn't count."));

        await pair.CleanReturnAsync();
    }
}
