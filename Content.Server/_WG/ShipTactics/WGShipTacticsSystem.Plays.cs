using System.Linq;
using System.Numerics;
using Content.Server._Mono.FireControl;
using Content.Server.Shuttles.Components;
using Content.Shared._Crescent.ShipShields;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.ShipTactics;

/// <summary>
/// The plays a pack flies and each ship's place in them. The leader's doctrine picks the play; a ship's own doctrine
/// says when it runs in, falls back and what its guns aim for.
/// </summary>
public sealed partial class WGShipTacticsSystem
{
    /// <summary>The speed from which a target counts as under way, so it has a bow to cross and a stern to take.</summary>
    private const float HeadingSpeed = 4f;

    /// <summary>How far, in radians, the remembered heading of a target turns each time the packs are worked out.</summary>
    private const float HeadingStep = 0.15f;

    /// <summary>The speed from which a target making away from the pack counts as running.</summary>
    private const float BlockSpeed = 6f;

    /// <summary>How far past its shadowing distance a ship still counts as in place.</summary>
    private const float ShadowSlack = 1.25f;

    /// <summary>A slashing pack's wait between runs as a share of its doctrine's, and how much faster its wolves circle.</summary>
    private const float SlashGap = 0.5f;
    private const float SlashPace = 1.2f;

    /// <summary>How much faster than its ring a kiting wolf circles.</summary>
    private const float KitePace = 1.15f;

    /// <summary>How long the ship a pack screens, and a point to aim for on a target, are kept before being looked for again.</summary>
    private static readonly TimeSpan GuardedLifetime = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan AimLifetime = TimeSpan.FromSeconds(5);

    /// <summary>Lanes ships circle in; those of one lane round one target space themselves out.</summary>
    private const int LaneLine = 2;
    private const int LaneBack = 3;

    private readonly HashSet<EntityUid> _runners = new();
    private readonly Dictionary<(EntityUid Target, EntityUid From, WGTacticAim Aim), (TimeSpan Until, Vector2? Point)> _aims = new();

    /// <summary>What a pack sees of its fight this tick.</summary>
    private readonly record struct Scene(Vector2 Centre, Vector2 Middle, MapId Map, float Strength, float HurtShare, bool Running,
        Vector2? ToGuarded);

    /// <summary>A ship's place: an orbit at a radius, a station as metres from the target's middle, or straight into it.</summary>
    private readonly record struct Slot(float Radius, bool Clockwise, Vector2? Station = null, int Lane = -1, float Pace = 1f,
        bool Ram = false);

    /// <summary>Reads the fight: where the target is and is making for, where the pack is, how strong it still is and whom it guards.</summary>
    private Scene Survey(Pack pack, List<Fighter> ships, Fighter leader, TimeSpan now)
    {
        var focus = pack.Focus!.Value;
        var centre = Centre(focus);
        var velocity = TryComp<PhysicsComponent>(focus, out var body) ? body.LinearVelocity : Vector2.Zero;
        var speed = velocity.Length();
        if (speed >= HeadingSpeed)
        {
            var wanted = MathF.Atan2(velocity.Y, velocity.X);
            pack.Heading = pack.Heading is { } held ? WGPackGeometry.Turn(held, wanted, HeadingStep) : wanted;
        }

        var middle = Middle(Main(ships));
        var fit = 0f;
        var hurt = 0;
        foreach (var ship in ships)
        {
            var member = _members[ship.Grid];
            fit += member.Fit;
            if (member.Fit < HurtFit)
                hurt++;
        }

        var running = speed >= BlockSpeed && Vector2.Dot(velocity, centre - middle) > 0f;
        return new Scene(centre, middle, Transform(focus).MapID, WGPackGeometry.Strength(fit, pack.Most), hurt / (float) ships.Count,
            running, Guarded(pack, leader, centre, now));
    }

    /// <summary>
    /// The way from the target to a ship of the pack's formation that is not in the fight because it runs from
    /// attackers, has no guns or is a player's, for a pack whose doctrine screens; null when there is none.
    /// </summary>
    private Vector2? Guarded(Pack pack, Fighter leader, Vector2 centre, TimeSpan now)
    {
        if (leader.Doctrine.Screeners <= 0)
        {
            pack.Guarded = null;
            return null;
        }

        if (now >= pack.NextGuarded)
        {
            pack.NextGuarded = now + GuardedLifetime;
            pack.Guarded = null;
            var map = Transform(leader.Grid).MapID;
            foreach (var grid in _escorts.GetFormation(leader.Grid))
            {
                // An armed ship its own crew still fights needs no screen; a player's ship the pack escorts does.
                if (pack.Ships.Contains(grid) || TerminatingOrDeleted(grid) || Transform(grid).MapID != map
                    || _alerts.NpcFlown(grid) && !_runners.Contains(grid) && _status.GunCount(grid) > 0)
                    continue;

                pack.Guarded = grid;
                break;
            }
        }

        return pack.Guarded is { } guarded && !TerminatingOrDeleted(guarded) ? Centre(guarded) - centre : null;
    }

    /// <summary>Counts a small pack's guns against its target's, every few seconds; a larger pack or a reckless leader never minds the odds.</summary>
    private void Odds(Pack pack, List<Fighter> ships, Fighter leader, TimeSpan now)
    {
        var mark = leader.Doctrine.StandOffAt;
        if (ships.Count > WGPackGeometry.SmallPack || mark <= 0f || _members[leader.Grid].Temper == WGTacticTemper.Reckless
            || pack.Focus is not { } focus)
        {
            pack.Outgunned = false;
            return;
        }

        if (now < pack.NextOdds)
            return;

        pack.NextOdds = now + OddsInterval;
        var own = ships.Sum(s => _status.GunCount(s.Grid) * _members[s.Grid].Fit);
        pack.Outgunned = WGPackGeometry.Outgunned(own, _status.GunCount(focus) * _status.HullShare(focus), mark, pack.Outgunned);
    }

    /// <summary>
    /// Whether a pack is in any state to give ground: two ships or more, or the last of a pack that had them, unless
    /// that one is reckless.
    /// </summary>
    private bool GivesGround(Pack pack, List<Fighter> ships)
    {
        return ships.Count >= 2 || pack.Most >= 2 && _members[ships[0].Grid].Temper != WGTacticTemper.Reckless;
    }

    /// <summary>
    /// Picks the pack's play: a new target is shadowed first by a pack that gathers, a weakened pack gives ground or
    /// closes into a wheel, one or two ships that are outgunned keep their distance, and otherwise the leader's doctrine
    /// weighs the plays the pack can fly. A play that is costing the pack too much is dropped for another.
    /// </summary>
    private void Choose(Pack pack, List<Fighter> ships, int wolves, int lines, Fighter leader, Scene scene, TimeSpan now)
    {
        var doctrine = leader.Doctrine;
        // The halves of a pack giving ground change places, whoever called the play.
        if (pack.Play == WGTacticPlay.Leapfrog && now >= pack.NextSwap)
        {
            pack.Phase++;
            pack.NextSwap = now + TimeSpan.FromSeconds(doctrine.SwapTime);
        }

        // Counted under a held play too: whether ships run in still hangs on it.
        Odds(pack, ships, leader, now);
        if (pack.Forced is { } forced)
        {
            pack.Fresh = false;
            if (pack.Play != forced || pack.Rethink == TimeSpan.Zero)
                Begin(pack, forced, ships, leader, scene, now);
            pack.Rethink = TimeSpan.MaxValue;
            return;
        }

        if (pack.Fresh)
        {
            pack.Fresh = false;
            pack.Rethink = now;
            if (doctrine.ShadowAllies > 0 && ships.Count > 1 && !UnderFire())
            {
                pack.ShadowUntil = now + TimeSpan.FromSeconds(doctrine.ShadowTime);
                Begin(pack, WGTacticPlay.Shadow, ships, leader, scene, now);
                return;
            }
        }

        if (pack.Play == WGTacticPlay.Shadow)
        {
            var needed = Math.Min(doctrine.ShadowAllies + 1, ships.Count);
            var placed = ships.Count(s => (_transform.GetWorldPosition(s.Grid) - Centre(s.Target)).Length()
                                          <= BaseRadius(s) * doctrine.ShadowRadius * ShadowSlack);
            // Waiting out there is no use once the target hits them from past their own reach.
            if (ships.Count > 1 && now < pack.ShadowUntil && placed < needed && !UnderFire())
                return;

            if (ships.Count > 1)
                Say(pack, leader.Grid, "spring", now);
            pack.Rethink = now;
        }

        if (pack.Play == WGTacticPlay.Leapfrog)
        {
            if (GivesGround(pack, ships) && now < pack.RetreatUntil && scene.Strength < doctrine.RecoverAbove)
                return;

            pack.NextRetreat = now + TimeSpan.FromSeconds(doctrine.RetreatRest);
            pack.Rethink = now;
        }
        else if (doctrine.RetreatBelow > 0f && GivesGround(pack, ships) && now >= pack.NextRetreat && scene.Strength < doctrine.RetreatBelow)
        {
            pack.RetreatUntil = now + TimeSpan.FromSeconds(doctrine.RetreatTime);
            pack.NextSwap = now + TimeSpan.FromSeconds(doctrine.SwapTime);
            Begin(pack, WGTacticPlay.Leapfrog, ships, leader, scene, now);
            return;
        }

        if (doctrine.WheelAt > 0f && wolves >= 3 && scene.HurtShare >= doctrine.WheelAt)
        {
            if (pack.Play != WGTacticPlay.Wheel)
                Begin(pack, WGTacticPlay.Wheel, ships, leader, scene, now);
            return;
        }

        if (pack.Play == WGTacticPlay.Wheel)
            pack.Rethink = now;

        pack.Best = MathF.Max(pack.Best, scene.Strength);
        if (now >= pack.Began + PlayTrial && WGPackGeometry.Failing(pack.Best, scene.Strength, doctrine.AbandonLoss))
        {
            pack.Failed[pack.Play] = now + PlayRest;
            pack.Best = scene.Strength;
            pack.Rethink = now;
            _numob.Log(leader.Pilot, $"ShipAbandon{pack.Play}", score: scene.Strength);
        }

        // Kiting that is failing too is given up while the doctrine has another play to fly.
        if (pack.Outgunned && Flyable(pack, WGTacticPlay.Kite, ships, wolves, lines)
            && (!Resting(WGTacticPlay.Kite) || !doctrine.Plays.Keys.Any(play => !Resting(play) && Flyable(pack, play, ships, wolves, lines))))
        {
            if (pack.Play != WGTacticPlay.Kite)
                Begin(pack, WGTacticPlay.Kite, ships, leader, scene, now);
            // It thinks again as soon as the odds are better.
            pack.Rethink = now;
            pack.Counted = ships.Count;
            return;
        }

        // A pack that gained or lost a ship thinks again at once: a second wolf opens the pincer, a lost one may close it.
        var resized = ships.Count != pack.Counted;
        pack.Counted = ships.Count;
        if (now < pack.Rethink && !resized && Flyable(pack, pack.Play, ships, wolves, lines))
            return;

        // A play given up as failing is left alone while another is open. Of the rest the one just flown is passed over,
        // so a pack does not look stuck, but never for one that failed.
        var plays = doctrine.Plays.Keys.Where(play => Flyable(pack, play, ships, wolves, lines)).OrderBy(play => play).ToList();
        if (plays.Any(play => !Resting(play)))
            plays.RemoveAll(Resting);
        if (plays.Count > 1 && now >= pack.Rethink && !resized)
            plays.Remove(pack.Play);

        var pick = WGPackGeometry.Pick(plays.Select(play => doctrine.Plays[play]).ToList(), _random.NextFloat());
        var next = pick >= 0 ? plays[pick] : WGTacticPlay.Encircle;
        pack.Rethink = now + TimeSpan.FromSeconds(_random.NextFloat(doctrine.RethinkMin, MathF.Max(doctrine.RethinkMin, doctrine.RethinkMax)));
        // A bait that left the pack is replaced, though the play stays.
        var baitLost = next == WGTacticPlay.Bait && (pack.Bait is not { } bait || ships.All(s => s.Grid != bait));
        if (next != pack.Play || baitLost || pack.Play is WGTacticPlay.Shadow or WGTacticPlay.Leapfrog or WGTacticPlay.Wheel)
            Begin(pack, next, ships, leader, scene, now);

        bool Resting(WGTacticPlay play) => pack.Failed.TryGetValue(play, out var until) && now < until;
        bool UnderFire() => ships.Any(ship => _members[ship.Grid] is { Outranged: true, Quarry: null });
    }

    /// <summary>Whether a pack has the ships for a play a doctrine may weigh; the plays a pack falls into by need are never weighed.</summary>
    private bool Flyable(Pack pack, WGTacticPlay play, List<Fighter> ships, int wolves, int lines)
    {
        return play switch
        {
            WGTacticPlay.Encircle => true,
            WGTacticPlay.Pincer => wolves >= 2,
            WGTacticPlay.HammerAnvil => wolves >= 1 && lines >= 1,
            WGTacticPlay.CrossT => lines >= 1 && pack.Heading != null,
            WGTacticPlay.Slash => wolves >= 1,
            // With two, the bait would face the target's guns with one ship to answer for it.
            WGTacticPlay.Bait => wolves > WGPackGeometry.SmallPack,
            // The edge of its own reach is no place to be against guns that carry further.
            WGTacticPlay.Kite => !pack.Outreached && ships.Any(ship => Reach(ship.Grid) > 0f),
            _ => false,
        };
    }

    /// <summary>Starts a play: the pack's own side of the target is where it is now, each pilot's numob log names the play and the leader calls it.</summary>
    private void Begin(Pack pack, WGTacticPlay play, List<Fighter> ships, Fighter leader, Scene scene, TimeSpan now)
    {
        pack.Play = play;
        pack.Began = now;
        pack.Best = scene.Strength;
        var toPack = scene.Middle - scene.Centre;
        pack.Axis = toPack.LengthSquared() > 1f ? MathF.Atan2(toPack.Y, toPack.X) : 0f;
        pack.Bait = null;
        if (play == WGTacticPlay.Bait)
        {
            // The wolf already nearest the target's bow, or with no bow nearest the pack's own side, draws its eye.
            var front = WGPackGeometry.Direction(pack.Heading ?? pack.Axis);
            pack.Bait = ships.Where(s => _members[s.Grid].Role == WGTacticRole.Wolf)
                .OrderByDescending(s => Vector2.Dot(_transform.GetWorldPosition(s.Grid) - scene.Centre, front))
                .Select(s => (EntityUid?) s.Grid).FirstOrDefault();
        }

        var at = new MapCoordinates(scene.Centre, scene.Map);
        foreach (var ship in ships)
            _numob.Log(ship.Pilot, $"ShipPlay{play}", at, scene.Strength);

        Call(pack, ships, leader, play, now);
    }

    /// <summary>Moves ships between holding their place, running in, falling back, heading a runner off and screening.</summary>
    private void Stances(Pack pack, List<Fighter> ships, Fighter leader, Scene scene, TimeSpan now)
    {
        // A pack that shadows, wheels or gives ground moves as one: nobody breaks off on its own.
        var together = pack.Play is WGTacticPlay.Shadow or WGTacticPlay.Wheel or WGTacticPlay.Leapfrog;
        var small = ships.Count <= WGPackGeometry.SmallPack;
        Member? striker = null;
        foreach (var ship in ships)
        {
            var member = _members[ship.Grid];
            // A reckless crew whose hull is far enough gone takes the target with it; only a berth at a station calls it off.
            if (member.Stance == WGTacticStance.Ram && _encounters.DockedAtStation(ship.Target))
                member.Stance = WGTacticStance.Ring;

            if (member.Stance == WGTacticStance.Ram || Rams(ship, member, pack))
            {
                if (member.Stance != WGTacticStance.Ram)
                {
                    member.Stance = WGTacticStance.Ram;
                    _numob.Log(ship.Pilot, "ShipRam", score: member.Hull);
                    Say(pack, ship.Grid, "ram", now);
                }

                continue;
            }

            // A run that goes badly is broken off, not flown to its end.
            if (member.Stance == WGTacticStance.Run && member.Temper != WGTacticTemper.Reckless
                && (member.RunFit - member.Fit >= RunLoss || Hurt(ship, member)))
                member.Until = now;

            // Nobody covers a ship of a small pack, so it stays back while its shield is down.
            var mending = small && member.Stance == WGTacticStance.Withdraw && member.ShieldDown && now < member.WithdrewAt + SmallWithdrawMost;
            // A ship keeping out of a longer reach stays out until its time is up, whatever the others do.
            var over = member.Clear > 0f ? now >= member.Until : together || now >= member.Until && !mending;
            if (member.Stance is WGTacticStance.Run or WGTacticStance.Withdraw && over)
            {
                member.Clear = 0f;
                if (small && member.Stance == WGTacticStance.Withdraw)
                    member.NextWithdraw = now + SmallWithdrawRest;
                if (member.Stance == WGTacticStance.Withdraw && ships.Count > 1 && !together)
                    Say(pack, ship.Grid, "back", now, quiet: 40f);
                member.Stance = WGTacticStance.Ring;
            }

            // Blocking, screening and hunting are given afresh each time, so they end with their reason.
            if (member.Stance is WGTacticStance.Block or WGTacticStance.Screen or WGTacticStance.Hunt)
                member.Stance = WGTacticStance.Ring;

            if (member.Quarry != null && member.Stance is WGTacticStance.Ring or WGTacticStance.Run)
                member.Stance = WGTacticStance.Hunt;

            if (member.Stance == WGTacticStance.Run)
                striker = member;
        }

        if (together)
            return;

        // A ship with its shield down or its hull opened falls back while the others keep the target busy. One or two
        // ships fall back whether or not anyone stays in.
        foreach (var ship in ships)
        {
            var member = _members[ship.Grid];
            if (member.Stance == WGTacticStance.Withdraw || now < member.NextWithdraw || !Hurt(ship, member))
                continue;

            if (!small && ships.Count(s => _members[s.Grid].Stance != WGTacticStance.Withdraw) < 2)
                break;

            if (striker == member)
                striker = null;
            member.Stance = WGTacticStance.Withdraw;
            member.WithdrewAt = now;
            member.Until = now + WithdrawLength;
            member.NextWithdraw = now + WithdrawRest;
            _numob.Log(ship.Pilot, "ShipWithdraw", score: member.Fit);
            if (ships.Count > 1 && Say(pack, ship.Grid, "withdraw", now, quiet: 40f)
                && ships.FirstOrDefault(s => s.Grid != ship.Grid && _members[s.Grid].Stance != WGTacticStance.Withdraw) is { Grid.Valid: true } cover)
                Say(pack, cover.Grid, "cover", now, ally: ship.Grid, delay: 3f);
        }

        Screen(pack, ships, leader, scene, now);
        Block(pack, ships, leader, scene, now);

        // One wolf at a time cuts in close, each in its turn.
        if (pack.Play == WGTacticPlay.Kite || pack.Outgunned || striker != null || now < pack.NextRun)
            return;

        var ready = ships.Where(s => _members[s.Grid] is { Role: WGTacticRole.Wolf, Stance: WGTacticStance.Ring } member
                                     && s.Doctrine.Runs && member.Temper != WGTacticTemper.Cautious
                                     && member.Hull >= RunHull && s.Grid != pack.Bait && now >= member.NextRun
                                     && (member.Temper == WGTacticTemper.Reckless || !member.ShieldDown && !Hurt(s, member))).ToList();
        var gap = RunGap(leader.Doctrine) * (pack.Play == WGTacticPlay.Slash ? SlashGap : 1f);
        pack.NextRun = now + gap;
        if (ready.Count == 0)
            return;

        var next = ready[pack.Turn++ % ready.Count];
        var runner = _members[next.Grid];
        runner.Stance = WGTacticStance.Run;
        runner.Until = now + RunLength;
        runner.NextRun = runner.Until + gap * WGPackGeometry.RunRest;
        runner.RunFit = runner.Fit;
        _numob.Log(next.Pilot, "ShipRun");
        if (ships.Count > 1)
            Say(pack, next.Grid, "run", now, quiet: 45f);
    }

    /// <summary>Puts the wolves nearest a guarded ship between it and the target.</summary>
    private void Screen(Pack pack, List<Fighter> ships, Fighter leader, Scene scene, TimeSpan now)
    {
        if (scene.ToGuarded is not { } toGuarded || leader.Doctrine.Screeners <= 0)
            return;

        var guarded = scene.Centre + toGuarded;
        var screen = ships.Where(s => _members[s.Grid] is { Role: WGTacticRole.Wolf, Stance: WGTacticStance.Ring })
            .OrderBy(s => (_transform.GetWorldPosition(s.Grid) - guarded).LengthSquared()).Take(leader.Doctrine.Screeners).ToList();
        foreach (var ship in screen)
            _members[ship.Grid].Stance = WGTacticStance.Screen;

        if (screen.Count > 0 && pack.Guarded is { } ward)
            Say(pack, screen[0].Grid, "screen", now, ally: ward, quiet: 90f);
    }

    /// <summary>Sends the wolves already furthest ahead of a running target on to head it off.</summary>
    private void Block(Pack pack, List<Fighter> ships, Fighter leader, Scene scene, TimeSpan now)
    {
        if (!scene.Running || pack.Heading is not { } heading)
            return;

        var free = ships.Where(s => _members[s.Grid] is { Role: WGTacticRole.Wolf, Stance: WGTacticStance.Ring }).ToList();
        var count = WGPackGeometry.Blockers(free.Count, leader.Doctrine.BlockShare);
        if (count <= 0)
            return;

        var ahead = WGPackGeometry.Direction(heading);
        var blockers = free.OrderByDescending(s => Vector2.Dot(_transform.GetWorldPosition(s.Grid) - scene.Centre, ahead)).Take(count).ToList();
        foreach (var ship in blockers)
            _members[ship.Grid].Stance = WGTacticStance.Block;

        Say(pack, blockers[0].Grid, "block", now, quiet: 60f);
    }

    /// <summary>How long a pack waits between one run and the next.</summary>
    private TimeSpan RunGap(WGShipDoctrineComponent doctrine)
    {
        return TimeSpan.FromSeconds(_random.NextFloat(doctrine.RunGapMin, MathF.Max(doctrine.RunGapMin, doctrine.RunGapMax)));
    }

    /// <summary>
    /// Whether a ship has reason to fall back by its own doctrine and temper: its hull is opened, or its shield is
    /// down and recharging. A reckless crew never has.
    /// </summary>
    private static bool Hurt(Fighter ship, Member member)
    {
        if (member.Temper == WGTacticTemper.Reckless)
            return false;

        var doctrine = ship.Doctrine;
        return member.Hull < WGPackGeometry.WithdrawAt(member.Temper, doctrine.WithdrawHull) || doctrine.WithdrawOnShield && member.ShieldDown;
    }

    /// <summary>
    /// Whether a ship turns to ramming: a reckless crew, a hull under its doctrine's share and a target not far bigger
    /// than itself. A ship berthed at a station is never rammed.
    /// </summary>
    private bool Rams(Fighter ship, Member member, Pack pack)
    {
        if (member.Temper != WGTacticTemper.Reckless || ship.Doctrine.RamHull <= 0f || member.Hull >= ship.Doctrine.RamHull
            || pack.Focus != ship.Target || _encounters.DockedAtStation(ship.Target))
            return false;

        return Tiles(ship.Target) <= MathF.Max(Tiles(ship.Grid), 1) * ship.Doctrine.RamSize;
    }

    /// <summary>How many filled tiles a hull has now.</summary>
    private int Tiles(EntityUid grid)
    {
        return TryComp<Robust.Shared.Map.Components.MapGridComponent>(grid, out var hull) ? _maps.GetFilledTileCount((grid, hull)) : 0;
    }

    /// <summary>The distance a ship of a temper keeps, as a share of a steady one's.</summary>
    private static float Boldness(WGTacticTemper temper, WGShipDoctrineComponent doctrine)
    {
        return temper switch
        {
            WGTacticTemper.Cautious => doctrine.CautiousRange,
            WGTacticTemper.Aggressive => doctrine.AggressiveRange,
            WGTacticTemper.Reckless => doctrine.RecklessRange,
            _ => 1f,
        };
    }

    /// <summary>Whether a ship's shield is down and recharging.</summary>
    private bool ShieldDown(EntityUid grid)
    {
        var shields = EntityQueryEnumerator<ShipShieldEmitterComponent, TransformComponent>();
        while (shields.MoveNext(out _, out var shield, out var xform))
        {
            if (xform.GridUid == grid && shield.Recharging)
                return true;
        }

        return false;
    }

    /// <summary>The ring a ship's places are measured from: its profile's attack range, or an order's wider one.</summary>
    private static float BaseRadius(Fighter ship)
    {
        return MathF.Max(MathF.Max(ship.Duty.Navigation.AttackRange, ship.Duty.RequestedLoiterRadius), MinRadius);
    }

    /// <summary>A ship's place in its pack's play, for its role and stance.</summary>
    private Slot Place(Pack pack, Fighter ship, Member member, WGShipDoctrineComponent doctrine, int wolves, int lines, Scene scene)
    {
        // A cautious crew keeps further out and a bold one closer, whatever the play; none goes under the least ring.
        var ring = MathF.Max(BaseRadius(ship) * Boldness(member.Temper, ship.Doctrine), MinRadius);
        var reach = Reach(ship.Grid);
        var wolf = member.Role == WGTacticRole.Wolf;
        var around = WGPackGeometry.Clockwise(member.Role, member.Ring);
        var lane = wolf ? member.Ring : LaneLine;
        // The place the rings give, which every play falls back on.
        var plain = new Slot(WGPackGeometry.Radius(member.Role, member.Stance, member.Ring, ring, reach, pack.Crippled), around, Lane: lane);

        switch (member.Stance)
        {
            case WGTacticStance.Ram:
                return new Slot(MinRadius, around, Ram: true);
            case WGTacticStance.Withdraw:
                return plain with { Lane = LaneBack, Radius = MathF.Max(plain.Radius, member.Clear) };
            case WGTacticStance.Hunt when ship.Target == member.Quarry:
                return new Slot(WGPackGeometry.Limit(ring, reach), around);
            case WGTacticStance.Block when pack.Heading is { } way:
                return Station(WGPackGeometry.Direction(way) * WGPackGeometry.Limit(ring, reach));
            // The guarded ship's bearing is measured from the pack's focus; a station is held off the ship's own target.
            case WGTacticStance.Screen when scene.ToGuarded is { } toGuarded:
                return Station(WGPackGeometry.Screen(ship.Target == pack.Focus ? toGuarded : scene.Centre + toGuarded - Centre(ship.Target), ring));
        }

        // A wolf on a station closes along its own bearing for a run, and the whole pack closes on a target that cannot move.
        var bold = member.Temper is WGTacticTemper.Aggressive or WGTacticTemper.Reckless ? WGPackGeometry.BoldRun : 1f;
        var close = (member.Stance == WGTacticStance.Run ? WGPackGeometry.RunIn * bold : 1f) * (pack.Crippled ? WGPackGeometry.CloseIn : 1f);
        var standOff = WGPackGeometry.Radius(WGTacticRole.Line, WGTacticStance.Ring, 0, ring, reach);
        switch (pack.Play)
        {
            case WGTacticPlay.Shadow:
                return new Slot(ring * doctrine.ShadowRadius, around, Lane: lane);

            case WGTacticPlay.Pincer when wolf:
                return Station(WGPackGeometry.Direction(WGPackGeometry.PincerBearing(pack.Axis, member.Index))
                               * WGPackGeometry.Limit(ring * close, reach));

            case WGTacticPlay.HammerAnvil when wolf:
                return Station(WGPackGeometry.Direction(WGPackGeometry.Fan(pack.Axis + MathF.PI, member.Index, wolves, WGPackGeometry.HammerFan))
                               * WGPackGeometry.Limit(ring * close, reach));

            case WGTacticPlay.Pincer or WGTacticPlay.HammerAnvil:
                return Station(WGPackGeometry.Abreast(pack.Axis, standOff, member.Index, lines, WGPackGeometry.LineSpacing));

            case WGTacticPlay.CrossT when pack.Heading is { } bow:
                return wolf
                    ? Station(WGPackGeometry.Direction(WGPackGeometry.Fan(bow + MathF.PI, member.Index, wolves, WGPackGeometry.SternFan))
                              * WGPackGeometry.Limit(ring * close, reach))
                    : Station(WGPackGeometry.Abreast(bow, standOff, member.Index, lines, WGPackGeometry.LineSpacing));

            case WGTacticPlay.Slash when wolf:
                return member.Stance == WGTacticStance.Run
                    ? new Slot(WGPackGeometry.Limit(ring * WGPackGeometry.SlashIn, reach), around, Lane: -1)
                    : new Slot(WGPackGeometry.Limit(ring * WGPackGeometry.SlashOut, reach), around, Lane: lane, Pace: SlashPace);

            case WGTacticPlay.Bait when wolf:
            {
                var front = pack.Heading ?? pack.Axis;
                return ship.Grid == pack.Bait
                    ? Station(WGPackGeometry.Direction(front) * WGPackGeometry.Limit(ring * WGPackGeometry.BaitOut, reach))
                    : Station(WGPackGeometry.Direction(WGPackGeometry.Fan(front + MathF.PI, member.Index, wolves, WGPackGeometry.SternFan))
                              * WGPackGeometry.Limit(ring * WGPackGeometry.SternIn * close, reach));
            }

            case WGTacticPlay.Kite:
                return new Slot(reach > 0f ? MathF.Max(reach * doctrine.KiteShare, MinRadius) : ring * WGPackGeometry.SlashOut, around,
                    Lane: lane, Pace: wolf ? KitePace : 1f);

            case WGTacticPlay.Wheel when wolf:
                return new Slot(WGPackGeometry.Limit(ring * WGPackGeometry.WheelRing, reach), false, Lane: 0);

            case WGTacticPlay.Leapfrog:
            {
                var order = wolf ? member.Index : wolves + member.Index;
                // The last ship of a pack has nobody to take turns with: it only falls back.
                return pack.Ships.Count == 1 || WGPackGeometry.FallsBack(order, pack.Phase)
                    ? new Slot(ring * WGPackGeometry.FallBack, around, Lane: LaneBack)
                    : new Slot(wolf ? WGPackGeometry.Limit(ring * WGPackGeometry.CoverRing, reach) : standOff, around, Lane: lane);
            }
        }

        return plain;

        // A station too near its target to tell a bearing from is no station.
        Slot Station(Vector2 offset) => offset.LengthSquared() >= 1f ? new Slot(offset.Length(), around, offset) : plain;
    }

    /// <summary>Hands a ship's pilot its place: the orbit or station to hold and the speed to hold it at.</summary>
    private void Fly(Fighter ship, Member member, Slot slot, float pace)
    {
        var settings = ship.Duty.Navigation;
        var cruise = settings.AttackSpeed > 0f
            ? settings.AttackSpeed
            : CompOrNull<ShuttleComponent>(ship.Grid)?.BaseMaxLinearVelocity ?? 30f;
        var far = slot.Station == null && FarOut(ship, slot.Radius);
        if (member.Outranged || member.Clear > 0f || far && member.Stance == WGTacticStance.Hunt)
            cruise = Flank(ship.Grid, cruise);

        var speed = member.Stance switch
        {
            WGTacticStance.Run or WGTacticStance.Ram => cruise * RunPace,
            WGTacticStance.Withdraw => cruise,
            // A station is made for at full speed; once on it there is nothing to pace.
            _ when slot.Station != null || far => cruise,
            _ when member.Role == WGTacticRole.Line => MathF.Max(cruise * LinePace * pace * slot.Pace, LineSpeedMin),
            _ => cruise * pace * slot.Pace,
        };

        // A speed of 0 would lift the limit altogether.
        _pilots.SetAttackPlan((ship.Pilot, ship.Duty), slot.Radius, MathF.Max(MathF.Round(speed), 1f), slot.Clockwise);
        _pilots.SetAttackStation((ship.Pilot, ship.Duty), slot.Station);
        _pilots.SetAttackRam((ship.Pilot, ship.Duty), slot.Ram);
        _pilots.SetAttackFacing((ship.Pilot, ship.Duty), Facing(ship, member, slot));
    }

    /// <summary>The point on a target, in its own frame, that a ship's gunners aim for; null for the hull as a whole.</summary>
    private Vector2? AimPoint(WGTacticAim aim, EntityUid target, EntityUid from, TimeSpan now)
    {
        switch (aim)
        {
            case WGTacticAim.Engines:
                return EnginePoint(target, now);
            case WGTacticAim.Centre:
                return null;
        }

        // A helm is one point for every ship; the gun to silence is the one nearest the ship that asks.
        var key = (target, aim == WGTacticAim.Helm ? EntityUid.Invalid : from, aim);
        if (_aims.TryGetValue(key, out var known) && now < known.Until)
            return known.Point;

        if (_aims.Count > 512)
            _aims.Clear();

        var point = aim == WGTacticAim.Helm ? HelmPoint(target) : GunPoint(target, from);
        _aims[key] = (now + AimLifetime, point);
        return point;
    }

    /// <summary>A target's anchored shuttle console, in its own frame; null when it has none.</summary>
    private Vector2? HelmPoint(EntityUid target)
    {
        var consoles = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == target && xform.Anchored)
                return xform.LocalPosition;
        }

        return null;
    }

    /// <summary>The ship weapon of a target nearest another ship, in the target's own frame; null when it has none.</summary>
    private Vector2? GunPoint(EntityUid target, EntityUid from)
    {
        var here = Vector2.Transform(_transform.GetWorldPosition(from), _transform.GetInvWorldMatrix(target));
        Vector2? nearest = null;
        var best = float.MaxValue;
        var guns = EntityQueryEnumerator<FireControllableComponent, TransformComponent>();
        while (guns.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid != target || !xform.Anchored)
                continue;

            var distance = (xform.LocalPosition - here).LengthSquared();
            if (distance >= best)
                continue;

            best = distance;
            nearest = xform.LocalPosition;
        }

        return nearest;
    }
}
