#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server.Electrocution;
using Content.Shared.Electrocution;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>
/// Report 3071: the grille under a diagonal window shocked whoever touched it, as only one of those windows counted as a
/// window.
/// </summary>
[TestFixture]
public sealed class DiagonalWindowGrilleTest
{
    [Test]
    public async Task NoGrilleUnderADiagonalWindowIsLive()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var entMan = server.EntMan;
        var protos = server.ResolveDependency<IPrototypeManager>();
        var maps = entMan.System<SharedMapSystem>();
        var electrocution = entMan.System<ElectrocutionSystem>();
        var covered = new List<(string Window, EntityUid Grille)>();
        EntityUid bare = default, victim = default;

        await server.WaitPost(() =>
        {
            var windows = protos.EnumeratePrototypes<EntityPrototype>()
                .Where(proto => !proto.Abstract && proto.ID.Contains("Window") && proto.ID.Contains("Diagonal"))
                .Select(proto => proto.ID)
                .ToList();
            var grid = maps.CreateGridEntity(map.MapId);
            for (var x = 0; x < windows.Count * 3; x++)
            {
                for (var y = 0; y < 6; y++)
                    maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }

            for (var i = 0; i < windows.Count; i++)
            {
                var at = new EntityCoordinates(grid.Owner, i * 3 + 0.5f, 0.5f);
                covered.Add((windows[i], entMan.SpawnAttachedTo("GrilleDiagonal", at)));
                entMan.SpawnAttachedTo(windows[i], at);
            }

            bare = entMan.SpawnAttachedTo("GrilleDiagonal", new EntityCoordinates(grid.Owner, 0.5f, 4.5f));
            victim = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid.Owner, 0.5f, 5.5f));

            // Live without a cable, so only what covers a grille decides.
            foreach (var grille in covered.Select(pane => pane.Grille).Append(bare))
                entMan.GetComponent<ElectrifiedComponent>(grille).RequirePower = false;
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(covered, Is.Not.Empty, "Precondition: there are diagonal windows.");
            var live = covered.Where(pane => electrocution.TryDoElectrifiedAct(pane.Grille, victim))
                .Select(pane => pane.Window)
                .ToList();
            Assert.That(live, Is.Empty, "The grilles under these windows are live: " + string.Join(", ", live));
            Assert.That(electrocution.TryDoElectrifiedAct(bare, victim), Is.True, "Precondition: a bare grille shocks.");
        });

        await pair.CleanReturnAsync();
    }
}
