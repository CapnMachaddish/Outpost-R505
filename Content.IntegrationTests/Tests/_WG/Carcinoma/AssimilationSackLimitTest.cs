#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.Carcinoma;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Carcinoma;

/// <summary>Report 2917: an assimilation sack breeds only while a living player is near, and only so many at a time.</summary>
[TestFixture]
[TestOf(typeof(WGAssimilationSackSystem))]
public sealed class AssimilationSackLimitTest
{
    private const string Sack = "AberrantFleshDigestiveSack";
    private const int MaxAlive = 3;

    /// <summary>How often the timer runs out: enough to fill the sack many times over.</summary>
    private const int Attempts = 40;

    [Test]
    public async Task SackNeedsAPlayerAndStopsAtItsCap()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var player = pair.Player!;

        EntityUid sack = default, human = default, ghost = default;
        await server.WaitPost(() =>
        {
            sack = entMan.SpawnAtPosition(Sack, map.GridCoords);
            human = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(500f, 0f), map.MapId));
            ghost = entMan.SpawnAtPosition("MobObserver", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(player, human);
        });

        await Breed();
        await server.WaitAssertion(() => Assert.That(Living(), Is.Empty, "The sack bred with its nearest player 500 metres off."));

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(player, ghost));
        await Breed();
        await server.WaitAssertion(() => Assert.That(Living(), Is.Empty, "The sack bred for a ghost."));

        await server.WaitPost(() =>
        {
            server.PlayerMan.SetAttachedEntity(player, human);
            server.System<SharedTransformSystem>().SetMapCoordinates(human, new MapCoordinates(new Vector2(30f, 0f), map.MapId));
        });
        await Breed();
        var first = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            first = Living();
            Assert.That(first, Has.Count.EqualTo(MaxAlive), "The sack didn't stop at its cap.");
            server.System<MobStateSystem>().ChangeMobState(first[0], MobState.Dead);
        });

        // A dead newborn makes room for one more.
        await Breed();
        await server.WaitAssertion(() =>
        {
            Assert.That(Living(), Has.Count.EqualTo(MaxAlive), "The sack didn't replace a dead newborn.");
            server.PlayerMan.SetAttachedEntity(player, null);
        });

        await pair.CleanReturnAsync();
        return;

        // Makes the sack's timer run out over and over.
        async Task Breed()
        {
            for (var i = 0; i < Attempts; i++)
            {
                await server.WaitPost(() => Hurry(server.ResolveDependency<IGameTiming>().CurTime));
                await server.WaitRunTicks(1);
            }
        }

        void Hurry(TimeSpan now)
        {
            entMan.GetComponent<WGAssimilationSackComponent>(sack).NextBirth = now;
        }

        List<EntityUid> Living()
        {
            var found = new List<EntityUid>();
            var query = entMan.EntityQueryEnumerator<MobStateComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var state, out var xform))
            {
                if (xform.MapID == map.MapId && uid != human && state.CurrentState != MobState.Dead)
                    found.Add(uid);
            }

            return found;
        }
    }
}
