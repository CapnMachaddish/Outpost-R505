#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.ShipPa;
using Content.Shared._WG.ShipPa;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.ShipPa;

/// <summary>A ship's horn is sent only to players in earshot, and starts its cooldown.</summary>
[TestFixture]
[TestOf(typeof(ShipAlertSystem))]
public sealed class ShipHornTest
{
    [Test]
    public async Task OnlyPlayersInEarshotAreSentTheHorn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;

        await server.WaitAssertion(() =>
        {
            var alerts = server.System<ShipAlertSystem>();
            var transforms = server.System<SharedTransformSystem>();
            var body = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);

            alerts.SoundHorn(grid);
            Assert.That(Listeners(), Is.EqualTo(new[] { 1 }), "Someone aboard hears it.");
            var alert = em.GetComponent<ShipAlertComponent>(grid);
            Assert.That(alert.NextHorn, Is.EqualTo(server.ResolveDependency<IGameTiming>().CurTime + alert.HornCooldown));

            transforms.SetCoordinates(body, new EntityCoordinates(map.MapUid, new Vector2(alert.HornRange + 50f, 0f)));
            alerts.SoundHorn(grid);
            Assert.That(Listeners().OrderBy(count => count), Is.EqualTo(new[] { 0, 1 }), "Someone past its range is never sent it.");
        });
        await pair.CleanReturnAsync();

        List<int> Listeners()
        {
            var counts = new List<int>();
            var query = em.AllEntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out var audio))
            {
                var file = audio.FileName;
                if (file.EndsWith("airhorn.ogg"))
                    counts.Add(audio.IncludedEntities?.Count ?? -1);
            }

            return counts;
        }
    }
}
