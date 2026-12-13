using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

/// <summary>A gunner under a warning-shot order lays the guns clear of the hull, whichever way it points (feedback 2083).</summary>
[TestFixture]
[TestOf(typeof(WGGunnerDutySystem))]
public sealed class WarningShotLayTest
{
    [Test]
    public async Task WarningShotIsLaidAbeam()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var alerts = server.System<WGCrewAlertSystem>();
        var gunners = server.System<WGGunnerDutySystem>();
        var xforms = server.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var shooter = maps.CreateGridEntity(map.MapId);
            maps.SetTile(shooter.Owner, shooter.Comp, Vector2i.Zero, map.Tile.Tile);
            var target = maps.CreateGridEntity(map.MapId);
            for (var y = 0; y < 30; y++)
            {
                maps.SetTile(target.Owner, target.Comp, new Vector2i(0, y), map.Tile.Tile);
            }

            // Dead ahead of a turned hull, where a shot laid off its bow would rake it from end to end.
            var turn = Angle.FromDegrees(30);
            var at = new Vector2(1000f, 1000f);
            xforms.SetWorldPosition(target.Owner, at);
            xforms.SetWorldRotation(target.Owner, turn);
            xforms.SetWorldPosition(shooter.Owner, at + turn.RotateVec(new Vector2(0f, 400f)));

            var duty = new WGGunnerDutyComponent();
            Assert.That(gunners.Lay(shooter.Owner, target.Owner, duty), Is.EqualTo(Vector2.Zero), "With no order the guns are laid on the ship.");

            alerts.ReportZoneWarning(shooter.Owner, "WGWarningShotLayTest", target.Owner);
            var aim = gunners.Lay(shooter.Owner, target.Owner, duty);
            alerts.EndZoneWarning(shooter.Owner, target.Owner);
            Assert.That(MathF.Abs(aim.X), Is.GreaterThan(30f), "The warning shot isn't laid to the side of the hull.");
            Assert.That(aim.Y, Is.InRange(0f, 30f), "The warning shot is laid along the hull, through it.");

            em.DeleteEntity(shooter.Owner);
            em.DeleteEntity(target.Owner);
        });

        await pair.CleanReturnAsync();
    }
}
