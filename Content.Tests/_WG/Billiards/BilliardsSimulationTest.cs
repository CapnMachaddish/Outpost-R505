using System.Linq;
using System.Numerics;
using Content.Shared._WG.Billiards;
using NUnit.Framework;

namespace Content.Tests._WG.Billiards;

/// <summary>The billiards table's physics: the rack, ball placement, pocketing and shots coming to rest.</summary>
[TestFixture]
public sealed class BilliardsSimulationTest
{
    private const float R = BilliardsSimulation.BallRadius;

    [Test]
    public void RackIsLegal()
    {
        var balls = BilliardsSimulation.Rack();
        Assert.That(balls, Has.Count.EqualTo(BilliardsSimulation.BallCount));
        Assert.That(balls.Any(ball => ball.Pocketed), Is.False);
        Assert.That(balls[BilliardsSimulation.CueBall].Position, Is.EqualTo(BilliardsSimulation.HeadSpot));

        for (var first = 0; first < balls.Count; first++)
        {
            var at = balls[first].Position;
            Assert.That(at.X, Is.InRange(R, BilliardsSimulation.Length - R), $"Ball {first} is off the felt.");
            Assert.That(at.Y, Is.InRange(R, BilliardsSimulation.Width - R), $"Ball {first} is off the felt.");

            for (var second = first + 1; second < balls.Count; second++)
            {
                Assert.That(Vector2.Distance(at, balls[second].Position), Is.GreaterThanOrEqualTo(R * 2f),
                    $"Balls {first} and {second} overlap.");
            }
        }
    }

    [Test]
    public void JoltPartwayLandsOnTheBallsWhereTheyAre()
    {
        var balls = BilliardsSimulation.Rack();
        var shot = new Vector2(3f, 0f);
        var jolt = new Vector2(0f, 1.5f);
        const float at = 0.1f;

        var plain = new BilliardsSimulation(balls, shot);
        var jolted = new BilliardsSimulation(balls, shot, new[] { new BilliardsJolt(jolt, at) });
        plain.AdvanceTo(at - 0.01f);
        jolted.AdvanceTo(at - 0.01f);
        Assert.That(jolted.Positions, Is.EqualTo(plain.Positions), "The jolt landed before its time.");

        plain.AdvanceTo(at + 0.05f);
        jolted.AdvanceTo(at + 0.05f);
        Assert.That(jolted.Positions[5].Y, Is.GreaterThan(plain.Positions[5].Y),
            "A ball at rest in the rack should roll with the jolt once it lands.");

        jolted.Finish();
        Assert.That(jolted.Elapsed, Is.GreaterThan(at));
    }

    [Test]
    public void JoltPartwayStillLandsAfterTheBallsStop()
    {
        // A gentle shot that stops before the jolt lands: the jolt still sets the balls rolling.
        var balls = BilliardsSimulation.Rack();
        var simulation = new BilliardsSimulation(balls, Vector2.Zero, new[] { new BilliardsJolt(new Vector2(1f, 0f), 0.5f) });
        simulation.AdvanceTo(0.4f);
        Assert.That(simulation.Positions[BilliardsSimulation.CueBall], Is.EqualTo(BilliardsSimulation.HeadSpot));

        simulation.Finish();
        Assert.That(simulation.Positions[BilliardsSimulation.CueBall].X, Is.GreaterThan(BilliardsSimulation.HeadSpot.X));
    }

    [Test]
    public void CueBallCannotBePlacedOnABallOrPocketOrRail()
    {
        var balls = BilliardsSimulation.Rack();
        Assert.That(BilliardsSimulation.CanPlace(balls, new Vector2(0.3f, 0.5f)), Is.True);
        Assert.That(BilliardsSimulation.CanPlace(balls, balls[1].Position), Is.False, "On a ball.");
        Assert.That(BilliardsSimulation.CanPlace(balls, new Vector2(0.04f, 0.04f)), Is.False, "In a corner pocket.");
        Assert.That(BilliardsSimulation.CanPlace(balls, new Vector2(0.01f, 0.5f)), Is.False, "Through the rail.");
    }

    [Test]
    public void FreeSpotStepsAsideFromABall()
    {
        var balls = BilliardsSimulation.Rack();
        var spot = BilliardsSimulation.FreeSpot(balls, BilliardsSimulation.FootSpot);
        Assert.That(spot, Is.Not.EqualTo(BilliardsSimulation.FootSpot), "The foot spot holds the head ball.");
        Assert.That(spot.X, Is.EqualTo(BilliardsSimulation.FootSpot.X));
    }

    [Test]
    public void FreeSpotLeavesAFullColumn()
    {
        var balls = Empty();
        balls[BilliardsSimulation.CueBall] = new BilliardsBall(Vector2.Zero, true);
        for (var ball = 1; ball < BilliardsSimulation.BallCount; ball++)
        {
            var offset = (ball - 8) * (R * 2f + 0.001f);
            balls[ball] = new BilliardsBall(BilliardsSimulation.HeadSpot + new Vector2(0f, offset), false);
        }

        var spot = BilliardsSimulation.FreeSpot(balls, BilliardsSimulation.HeadSpot);
        for (var ball = 1; ball < BilliardsSimulation.BallCount; ball++)
        {
            Assert.That(Vector2.Distance(spot, balls[ball].Position), Is.GreaterThanOrEqualTo(R * 2f),
                $"The spot sits on ball {ball}.");
        }
    }

    [Test]
    public void BreakScattersTheRackAndComesToRest()
    {
        var balls = BilliardsSimulation.Rack();
        var simulation = new BilliardsSimulation(balls, new Vector2(BilliardsSimulation.MaxSpeed, 0f));
        simulation.Finish();

        Assert.That(simulation.Elapsed, Is.GreaterThan(0f).And.LessThanOrEqualTo(BilliardsSimulation.MaxSeconds));
        Assert.That(simulation.Contacts, Is.GreaterThan(0));

        var moved = 0;
        for (var ball = 1; ball < BilliardsSimulation.BallCount; ball++)
        {
            if (simulation.Pocketed[ball] || Vector2.Distance(simulation.Positions[ball], balls[ball].Position) > R)
                moved++;
        }

        Assert.That(moved, Is.GreaterThan(1), "A full break should spread the rack.");
    }

    [Test]
    public void BallRolledIntoACornerIsPocketed()
    {
        var balls = Empty();
        balls[BilliardsSimulation.CueBall] = new BilliardsBall(new Vector2(0.5f, 0.5f), false);

        var simulation = new BilliardsSimulation(balls, Vector2.Normalize(new Vector2(-1f, -1f)) * 3f);
        simulation.Finish();

        Assert.That(simulation.Pocketed[BilliardsSimulation.CueBall], Is.True);
        Assert.That(simulation.PocketOrder, Is.EqualTo(new[] { BilliardsSimulation.CueBall }));
    }

    [Test]
    public void ReplayInStepsMatchesTheFinishedShot()
    {
        var balls = BilliardsSimulation.Rack();
        var velocity = new Vector2(4f, 0.3f);

        var whole = new BilliardsSimulation(balls, velocity);
        whole.Finish();

        var replay = new BilliardsSimulation(balls, velocity);
        for (var seconds = 0f; seconds <= whole.Elapsed + 1f; seconds += 1f / 60f)
        {
            replay.AdvanceTo(seconds);
        }

        replay.Finish();
        Assert.That(replay.Positions, Is.EqualTo(whole.Positions), "Clients replaying frame by frame end where the server did.");
        Assert.That(replay.Pocketed, Is.EqualTo(whole.Pocketed));
    }

    [Test]
    public void JoltRollsEveryBallButPocketedOnes()
    {
        var balls = BilliardsSimulation.Rack();
        balls[3] = new BilliardsBall(Vector2.Zero, true);

        var simulation = new BilliardsSimulation(balls, Vector2.Zero, new Vector2(0f, 1.5f));
        simulation.AdvanceTo(0.05f);

        for (var ball = 0; ball < BilliardsSimulation.BallCount; ball++)
        {
            if (ball == 3)
            {
                Assert.That(simulation.Positions[ball], Is.EqualTo(Vector2.Zero), "A pocketed ball stays pocketed.");
                continue;
            }

            Assert.That(simulation.Positions[ball].Y, Is.GreaterThan(balls[ball].Position.Y), $"Ball {ball} didn't roll.");
        }

        simulation.Finish();
        Assert.That(simulation.Elapsed, Is.LessThanOrEqualTo(BilliardsSimulation.MaxSeconds));
    }

    [Test]
    public void FirstHitIsTheFirstBallTheCueBallTouches()
    {
        var balls = Empty();
        balls[BilliardsSimulation.CueBall] = new BilliardsBall(new Vector2(0.5f, 0.5f), false);
        balls[5] = new BilliardsBall(new Vector2(1.0f, 0.5f), false);
        balls[9] = new BilliardsBall(new Vector2(1.5f, 0.5f), false);

        var straight = new BilliardsSimulation(balls, new Vector2(3f, 0f));
        straight.Finish();
        Assert.That(straight.FirstHit, Is.EqualTo(5));

        var away = new BilliardsSimulation(balls, new Vector2(0f, 0.5f));
        away.Finish();
        Assert.That(away.FirstHit, Is.EqualTo(-1), "A shot into the rail touches no ball.");
    }

    [Test]
    public void NoShotAndNoJoltLeavesTheTableStill()
    {
        var balls = BilliardsSimulation.Rack();
        var simulation = new BilliardsSimulation(balls, Vector2.Zero);
        simulation.Finish();
        Assert.That(simulation.Elapsed, Is.Zero);
    }

    /// <summary>A table with every object ball already pocketed.</summary>
    private static BilliardsBall[] Empty()
    {
        var balls = new BilliardsBall[BilliardsSimulation.BallCount];
        for (var ball = 1; ball < balls.Length; ball++)
        {
            balls[ball] = new BilliardsBall(Vector2.Zero, true);
        }

        return balls;
    }
}
