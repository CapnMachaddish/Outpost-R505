#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>
/// Report 3104: a wall unit with fixtures, such as a NanoMed, could only be used from the world's south side, whichever
/// way it or its ship was turned.
/// </summary>
[TestFixture]
public sealed class WallMountReachTest
{
    [TestCase(180, 0)]
    [TestCase(0, 90)]
    [TestCase(90, 180)]
    public async Task WallUnitIsReachedFromItsFace(int shipDegrees, int unitDegrees)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var transforms = entMan.System<SharedTransformSystem>();
        var interaction = entMan.System<SharedInteractionSystem>();
        EntityUid unit = default, inFront = default, behind = default;

        await server.WaitPost(() =>
        {
            var grid = maps.CreateGridEntity(map.MapId);
            for (var x = 0; x < 5; x++)
            {
                for (var y = 0; y < 5; y++)
                    maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }

            transforms.SetWorldRotation(grid.Owner, Angle.FromDegrees(shipDegrees));

            // An unturned unit faces south on its ship.
            var face = Angle.FromDegrees(unitDegrees).RotateVec(new Vector2(0f, -1f));
            face = new Vector2(MathF.Round(face.X), MathF.Round(face.Y));
            var wall = new Vector2(2.5f, 2.5f);
            entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid.Owner, wall));
            unit = entMan.SpawnAttachedTo("VendingMachineWallMedical", new EntityCoordinates(grid.Owner, wall));
            transforms.SetLocalRotation(unit, Angle.FromDegrees(unitDegrees));
            inFront = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid.Owner, wall + face));
            behind = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid.Owner, wall - face));
        });
        var reached = false;
        for (var tick = 0; tick < 60 && !reached; tick++)
        {
            await pair.RunTicksSync(1);
            await server.WaitPost(() => reached = interaction.InRangeUnobstructed(inFront, unit));
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(interaction.InRangeUnobstructed(inFront, unit), Is.True, "The unit can't be reached from its face.");
            Assert.That(interaction.InRangeUnobstructed(behind, unit), Is.False, "The unit was reached through its wall.");
        });

        await pair.CleanReturnAsync();
    }
}
