#nullable enable
using System.Collections.Generic;
using Content.Server._WG.Performance;
using Content.Server.CrewManifest;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Content.Server.StationRecords;
using Content.Server.StationRecords.Systems;
using Content.Shared.StationRecords;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>
/// A station records sync raised one record event per record it had read, and each event rebuilt the whole crew
/// manifest only to throw it away. The manifest is now built when a viewer asks, at most once a tick.
/// </summary>
[TestFixture]
[TestOf(typeof(CrewManifestSystem))]
public sealed class WGCrewManifestBuildTest
{
    [Test]
    public async Task RecordSyncBuildsNothingAndViewersShareOneBuild()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var manifest = server.System<CrewManifestSystem>();
        var records = server.System<StationRecordsSystem>();
        var before = 0;

        await server.WaitAssertion(() =>
        {
            var station = entMan.SpawnEntity(null, Robust.Shared.Map.MapCoordinates.Nullspace);
            var comp = entMan.AddComponent<StationRecordsComponent>(station);

            var keys = new List<StationRecordKey>();
            for (var i = 0; i < 50; i++)
            {
                keys.Add(records.AddRecordEntry(station, new GeneralStationRecord { Name = $"Crew {i}" }, comp));
            }

            // Reading a record marks it for the next sync, as consoles and purchases do.
            foreach (var key in keys)
            {
                Assert.That(records.TryGetRecord<GeneralStationRecord>(key, out _, comp), Is.True);
            }

            before = manifest.WGBuilds;
            records.Synchronize(station, comp);
            Assert.That(manifest.WGBuilds, Is.EqualTo(before), "A sync of 50 records should build no manifest.");

            manifest.GetCrewManifest();
            manifest.GetCrewManifest();
            Assert.That(manifest.WGBuilds, Is.EqualTo(before + 1), "Two viewers in one tick should share one build.");

            records.Synchronize(keys[0], comp);
            manifest.GetCrewManifest();
            Assert.That(manifest.WGBuilds, Is.EqualTo(before + 2), "A record change should make the next viewer rebuild.");

            entMan.DeleteEntity(station);
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            manifest.GetCrewManifest();
            Assert.That(manifest.WGBuilds, Is.EqualTo(before + 3), "A new tick should build the manifest again.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task JobTitleIndexMatchesTheLinearSearch()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protos = server.ProtoMan;
        var index = server.System<WGJobTitleIndexSystem>();

        await server.WaitAssertion(() =>
        {
            var titles = new HashSet<string> { "Unknown", "Not a job title" };
            foreach (var job in protos.EnumeratePrototypes<JobPrototype>())
            {
                titles.Add(job.LocalizedName);
            }

            foreach (var title in titles)
            {
                ProtoId<JobPrototype>? expected = null;
                foreach (var job in protos.EnumeratePrototypes<JobPrototype>())
                {
                    if (job.LocalizedName != title)
                        continue;

                    expected = job.ID;
                    break;
                }

                Assert.That(index.FindByLocalizedName(title), Is.EqualTo(expected), title);
            }

            Assert.That(index.FindByLocalizedName(null), Is.Null);
        });

        await pair.CleanReturnAsync();
    }
}
