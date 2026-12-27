using System.Collections.Generic;
using Content.Server._WG.EntityCensus;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.EntityCensus;

/// <summary>Each solution entity is counted under its solution's name.</summary>
[TestFixture]
[TestOf(typeof(WGSolutionCensusSystem))]
public sealed class SolutionCensusTest
{
    [Test]
    public async Task CountsSolutionsByName()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var census = server.System<WGSolutionCensusSystem>();
            var before = census.Count().GetValueOrDefault("puddle");
            var puddle = server.EntMan.SpawnAttachedTo("Puddle", map.GridCoords);
            Assert.That(census.Count().GetValueOrDefault("puddle"), Is.EqualTo(before + 1));
            server.EntMan.DeleteEntity(puddle);
        });

        await pair.CleanReturnAsync();
    }
}
