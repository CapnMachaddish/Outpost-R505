#nullable enable
using System.Collections.Generic;
using Content.Server.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Events;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>
/// The migration files are read once and every load still gets all of them, in lists of its own.
/// </summary>
[TestFixture]
[TestOf(typeof(MapMigrationSystem))]
public sealed class WGMigrationCacheTest
{
    [Test]
    public async Task LoadsShareOneRead()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var migrations = server.EntMan.System<MapMigrationSystem>();

        await server.WaitAssertion(() =>
        {
            BeforeEntityReadEvent Load()
            {
                var ev = new BeforeEntityReadEvent();
                server.EntMan.EventBus.RaiseEvent(EventSource.Local, ev);
                return ev;
            }

            var first = Load();
            var reads = migrations.WGReads;
            Assert.Multiple(() =>
            {
                Assert.That(reads, Is.GreaterThan(0));
                Assert.That(first.RenamedPrototypes, Is.Not.Empty);
                Assert.That(first.DeletedPrototypes, Is.Not.Empty);
            });

            // What one load does to its lists must not reach the next.
            var renamed = new Dictionary<string, string>(first.RenamedPrototypes);
            var deleted = new HashSet<string>(first.DeletedPrototypes);
            first.RenamedPrototypes.Clear();
            first.DeletedPrototypes.Clear();

            var second = Load();
            Assert.Multiple(() =>
            {
                Assert.That(migrations.WGReads, Is.EqualTo(reads), "The files should not be read again.");
                Assert.That(second.RenamedPrototypes, Is.EquivalentTo(renamed));
                Assert.That(second.DeletedPrototypes, Is.EquivalentTo(deleted));
            });
        });

        await pair.CleanReturnAsync();
    }
}
