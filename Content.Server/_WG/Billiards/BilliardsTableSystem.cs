using System.Linq;
using System.Numerics;
using Content.Shared._WG.Billiards;

namespace Content.Server._WG.Billiards;

/// <summary>Resolves each shot when its balls come to rest and scores it by the table's mode.</summary>
public sealed partial class BilliardsTableSystem : SharedBilliardsTableSystem
{
    private const int EightBall = 8;

    /// <summary>Table units per second of ball speed for each metre per second the grid is jolted.</summary>
    private const float JoltScale = 0.6f;

    /// <summary>Jolts that would roll the balls slower than this leave them where they are.</summary>
    private const float MinJoltSpeed = 0.15f;

    /// <summary>A jolt in the same tick as the shot still lands just after it, not on the balls at rest.</summary>
    private const float MinJoltAt = 0.001f;

    /// <summary>The most jolts one shot carries, so a long bombardment can't grow it without end.</summary>
    private const int MaxJolts = 16;

    /// <summary>A jolt this soon after the last one in a shot joins it rather than adding another.</summary>
    private const float JoltMergeSeconds = 0.05f;

    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Each rolling table's shot, already run to its end when it was taken, by shot number.</summary>
    private readonly Dictionary<EntityUid, (int Shot, BilliardsSimulation Simulation)> _finished = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGGridJoltEvent>(OnGridJolt);
        SubscribeLocalEvent<WGBilliardsTableComponent, ComponentShutdown>(OnShutdown);
    }

    /// <summary>Rolls every ball on the given table as if the floor under it lurched with this world velocity.</summary>
    public bool TryJolt(Entity<WGBilliardsTableComponent> ent, Vector2 worldVelocity)
    {
        var table = ent.Comp;
        var speed = MathF.Min(worldVelocity.Length() * JoltScale, BilliardsSimulation.MaxSpeed);
        if (!float.IsFinite(speed) || speed < MinJoltSpeed || table.Balls.Count != BilliardsSimulation.BallCount)
            return false;

        var jolt = Vector2.Normalize((-_transform.GetWorldRotation(ent)).RotateVec(worldVelocity)) * speed;

        // An impact while the balls roll, from a shot or an earlier impact, strikes them where they are: the shot
        // replays to that moment, the jolt lands, and it all settles as a jolt, so a spoiled shot scores nothing and its
        // shooter goes again. A rolling shot is never settled early, so no ball jumps ahead.
        if (table.ShotEnd is { } end && Timing.CurTime < end && table.ShotStart is { } start)
        {
            var at = MathF.Max((float) (Timing.CurTime - start).TotalSeconds, MinJoltAt);
            if (table.Jolts.Count > 0 && at - table.Jolts[^1].At < JoltMergeSeconds)
            {
                // Blows a moment apart, as from a ship grinding along something, land as one.
                var last = table.Jolts[^1];
                var merged = last.Velocity + jolt;
                if (merged.Length() > BilliardsSimulation.MaxSpeed)
                    merged = Vector2.Normalize(merged) * BilliardsSimulation.MaxSpeed;

                table.Jolts[^1] = last with { Velocity = merged };
            }
            else if (table.Jolts.Count < MaxJolts)
            {
                table.Jolts.Add(new BilliardsJolt(jolt, at));
            }
            else
            {
                // Past the cap the balls are already thrown about; they ride this one out.
                return false;
            }
        }
        else
        {
            if (table.ShotEnd != null)
                ResolveShot(ent);

            table.ShotVelocity = Vector2.Zero;
            table.Jolts.Clear();
            table.Jolts.Add(new BilliardsJolt(jolt, 0f));
            table.ShotStart = Timing.CurTime;
        }

        table.Shots++;
        table.Aimer = null;
        table.AimPower = 0f;
        table.ShotEnd = table.ShotStart!.Value + TimeSpan.FromSeconds(ShotSeconds(ent));
        Dirty(ent);

        Popup.PopupEntity(Loc.GetString("wg-billiards-popup-jolt"), ent);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        using var query = EntityQueryEnumerator<WGBilliardsTableComponent>();
        while (query.MoveNext(out var uid, out var table))
        {
            if (table.ShotEnd is not { } end || Timing.CurTime < end)
                continue;

            // A piece that no longer holds the game, or an oversized cluster, keeps its rack as it was until the
            // table is put back.
            if (table.MultiTile && (!TryGetRoot((uid, table), out var root) || root != uid))
                continue;

            ResolveShot((uid, table));
        }
    }

    /// <summary>Runs the shot to its end now and keeps the result for <see cref="ResolveShot"/>.</summary>
    protected override float ShotSeconds(Entity<WGBilliardsTableComponent> ent)
    {
        var table = ent.Comp;
        var simulation = new BilliardsSimulation(table.Balls, table.ShotVelocity, table.Jolts);
        simulation.Finish();
        _finished[ent] = (table.Shots, simulation);
        return simulation.Elapsed;
    }

    private void OnShutdown(Entity<WGBilliardsTableComponent> ent, ref ComponentShutdown args)
    {
        _finished.Remove(ent);
    }

    /// <summary>The finished run of the table's current shot, from when it was taken or, after a reload, anew.</summary>
    private BilliardsSimulation FinishedShot(Entity<WGBilliardsTableComponent> ent)
    {
        var table = ent.Comp;
        if (_finished.Remove(ent, out var cached) && cached.Shot == table.Shots)
            return cached.Simulation;

        var simulation = new BilliardsSimulation(table.Balls, table.ShotVelocity, table.Jolts);
        simulation.Finish();
        return simulation;
    }

    private void OnGridJolt(ref WGGridJoltEvent args)
    {
        var query = EntityQueryEnumerator<WGBilliardsTableComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var table, out var xform))
        {
            if (xform.GridUid != args.Grid || !xform.Anchored)
                continue;

            // Only the piece holding a multi-piece table's game has balls anyone sees.
            // A cluster over the piece limit holds no game, so its pieces' racks keep still.
            if (table.MultiTile && (!TryGetRoot((uid, table), out var root) || root != uid))
                continue;

            TryJolt((uid, table), args.Velocity);
        }
    }

    /// <summary>
    /// Settles balls a jolt moved. It is nobody's shot: no turn passes and nothing scores, but pocketed balls stay
    /// down, a pocketed cue ball comes back in hand, an early 8 is spotted and a cleared table is racked again.
    /// </summary>
    private void SettleJolt(Entity<WGBilliardsTableComponent> ent, List<int> sunk)
    {
        var table = ent.Comp;
        if (sunk.Count > 0)
            Popup.PopupEntity(Loc.GetString("wg-billiards-popup-jolt-sunk", ("count", sunk.Count)), ent);

        if (table.Finished || table.Mode is BilliardsMode.Unselected or BilliardsMode.Freeplay)
            return;

        if (table.Mode == BilliardsMode.SolidsStripes)
        {
            if (sunk.Contains(EightBall))
            {
                var spot = BilliardsSimulation.FreeSpot(table.Balls, BilliardsSimulation.FootSpot);
                table.Balls[EightBall] = new BilliardsBall(spot, false);
                Popup.PopupEntity(Loc.GetString("wg-billiards-popup-eight-spotted"), ent);
            }

            CountGroups(table);
            return;
        }

        if (ObjectBallsLeft(table) > 0)
            return;

        table.Balls = BilliardsSimulation.Rack();
        table.AwaitingBreak = true;
        table.BallInHand = false;
        Popup.PopupEntity(Loc.GetString("wg-billiards-popup-rerack"), ent);
    }

    private static int Leader(WGBilliardsTableComponent table)
    {
        var leader = -1;
        var tied = false;

        for (var index = 0; index < table.Players.Count; index++)
        {
            if (leader < 0 || table.Players[index].Score > table.Players[leader].Score)
            {
                leader = index;
                tied = false;
            }
            else if (table.Players[index].Score == table.Players[leader].Score)
            {
                tied = true;
            }
        }

        return tied ? -1 : leader;
    }

    private void ResolveShot(Entity<WGBilliardsTableComponent> ent)
    {
        var table = ent.Comp;
        var simulation = FinishedShot(ent);

        var sunk = simulation.PocketOrder.Where(ball => ball != BilliardsSimulation.CueBall).ToList();

        for (var ball = 0; ball < BilliardsSimulation.BallCount; ball++)
        {
            table.Balls[ball] = new BilliardsBall(simulation.Positions[ball], simulation.Pocketed[ball]);
        }

        var scratched = simulation.Pocketed[BilliardsSimulation.CueBall];
        if (scratched)
        {
            var spot = BilliardsSimulation.FreeSpot(table.Balls, BilliardsSimulation.HeadSpot);
            table.Balls[BilliardsSimulation.CueBall] = new BilliardsBall(spot, false);
            table.BallInHand = true;
        }

        table.ShotStart = null;
        table.ShotEnd = null;

        if (table.Jolts.Count > 0)
        {
            table.Jolts.Clear();
            SettleJolt(ent, sunk);
            Dirty(ent);
            return;
        }

        var breaking = table.AwaitingBreak;
        table.AwaitingBreak = false;
        table.LastActivity = Timing.CurTime;

        if (table.Mode == BilliardsMode.Freeplay || table.Turn >= table.Players.Count)
        {
            if (scratched)
                Popup.PopupEntity(Loc.GetString("wg-billiards-popup-scratch-anyone"), ent);
        }
        else
        {
            var shooter = table.Players[table.Turn].Name;
            if (scratched && table.Mode != BilliardsMode.FewestShots)
                Popup.PopupEntity(Loc.GetString("wg-billiards-popup-scratch", ("player", shooter)), ent);
            else if (sunk.Count > 0)
                Popup.PopupEntity(Loc.GetString("wg-billiards-popup-sunk", ("player", shooter), ("count", sunk.Count)),
                    ent);

            switch (table.Mode)
            {
                case BilliardsMode.Casual:
                    ScoreCasual(ent, sunk.Count);
                    break;
                case BilliardsMode.SolidsStripes:
                    ScoreSolidsStripes(ent, sunk, scratched, breaking, simulation.FirstHit);
                    break;
                case BilliardsMode.Killer:
                    ScoreKiller(ent, sunk.Count, scratched, breaking);
                    break;
                case BilliardsMode.FewestShots:
                    ScoreFewestShots(ent, scratched);
                    break;
            }
        }

        Dirty(ent);
    }

    private void ScoreCasual(Entity<WGBilliardsTableComponent> ent, int sunk)
    {
        var table = ent.Comp;
        var shooter = table.Players[table.Turn];
        table.Players[table.Turn] = shooter with { Score = shooter.Score + sunk };

        if (ObjectBallsLeft(table) == 0)
        {
            Finish(ent, Leader(table));
            return;
        }

        AdvanceTurn(table);
    }

    /// <summary>
    /// Whether the shot fouled by its first contact: hitting nothing, or, after the break, hitting first a ball that
    /// isn't the shooter's (the 8 once their group is down, any but the 8 on an open table).
    /// </summary>
    private static bool FirstHitFoul(int group, int pocketedBefore, int firstHit, bool breaking)
    {
        if (firstHit < 0)
            return true;

        if (breaking)
            return false;

        if (group == 0)
            return firstHit == EightBall;

        var onEight = (group & ~pocketedBefore) == 0;
        return onEight ? firstHit != EightBall : (group & (1 << firstHit)) == 0;
    }

    private void ScoreSolidsStripes(Entity<WGBilliardsTableComponent> ent,
        List<int> sunk,
        bool scratched,
        bool breaking,
        int firstHit)
    {
        var table = ent.Comp;
        if (breaking && sunk.Remove(EightBall))
        {
            var spot = BilliardsSimulation.FreeSpot(table.Balls, BilliardsSimulation.FootSpot);
            table.Balls[EightBall] = new BilliardsBall(spot, false);
            Popup.PopupEntity(Loc.GetString("wg-billiards-popup-eight-spotted"), ent);
        }

        var sunkMask = sunk.Aggregate(0, (mask, ball) => mask | (1 << ball));
        var shooter = table.Turn;
        var opponent = table.Players.Count == 2 ? 1 - shooter : -1;
        var group = GroupMask(table, shooter);
        var pocketedBefore = PocketedMask(table) & ~sunkMask;
        var foul = !scratched && FirstHitFoul(group, pocketedBefore, firstHit, breaking);

        if (sunk.Contains(EightBall))
        {
            var cleared = group != 0 && (group & ~pocketedBefore) == 0;
            if (!cleared)
            {
                var name = table.Players[shooter].Name;
                Popup.PopupEntity(Loc.GetString("wg-billiards-popup-early-eight", ("player", name)), ent);
            }

            CountGroups(table);
            Finish(ent, cleared && !scratched && !foul ? shooter : opponent);
            return;
        }

        if (foul)
        {
            var key = firstHit < 0 ? "wg-billiards-popup-foul-nohit" : "wg-billiards-popup-foul-wrongball";
            Popup.PopupEntity(Loc.GetString(key, ("player", table.Players[shooter].Name)), ent);
            CountGroups(table);
            AdvanceTurn(table);
            table.BallInHand = true;
            return;
        }

        if (table.SolidsPlayer < 0 && !scratched && sunk.Count > 0)
        {
            var solids = sunk[0] < EightBall;
            table.SolidsPlayer = solids ? shooter : 1 - shooter;
            var key = solids ? "wg-billiards-popup-solids" : "wg-billiards-popup-stripes";
            Popup.PopupEntity(Loc.GetString(key, ("player", table.Players[shooter].Name)), ent);
        }

        CountGroups(table);

        if (scratched || (sunkMask & GroupMask(table, shooter)) == 0)
            AdvanceTurn(table);
    }

    private void ScoreKiller(Entity<WGBilliardsTableComponent> ent, int sunk, bool scratched, bool breaking)
    {
        var table = ent.Comp;
        var shooter = table.Players[table.Turn];
        var lives = shooter.Score;

        if (scratched || (sunk == 0 && !breaking))
        {
            lives = Math.Max(0, lives - 1);
            var key = lives == 0 ? "wg-billiards-popup-out" : "wg-billiards-popup-life-lost";
            Popup.PopupEntity(Loc.GetString(key, ("player", shooter.Name)), ent);
        }

        table.Players[table.Turn] = shooter with { Score = lives };

        if (ObjectBallsLeft(table) == 0)
        {
            table.Balls = BilliardsSimulation.Rack();
            table.AwaitingBreak = true;
            table.BallInHand = false;
            Popup.PopupEntity(Loc.GetString("wg-billiards-popup-rerack"), ent);
        }

        if (!TryFinishKiller(ent))
            AdvanceTurn(table);
    }

    private void ScoreFewestShots(Entity<WGBilliardsTableComponent> ent, bool scratched)
    {
        var table = ent.Comp;
        var shooter = table.Players[table.Turn];
        table.Players[table.Turn] = shooter with { Score = shooter.Score + 1 };

        if (scratched)
        {
            table.BallInHand = false;
            Finish(ent, -1);
            return;
        }

        if (ObjectBallsLeft(table) == 0)
            Finish(ent, table.Turn);
    }
}
