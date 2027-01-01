using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.NpcSquads;

/// <summary>
/// What a squad decides each think: who leads, what it sees, whether it has had enough, and what its fire teams do.
/// </summary>
public sealed partial class WGSquadSystem
{
    /// <summary>How long after the last sight of an enemy a squad still counts itself in a fight.</summary>
    private static readonly TimeSpan ContactMemory = TimeSpan.FromSeconds(10);

    /// <summary>How long one fire team runs before the other takes its turn.</summary>
    private static readonly TimeSpan BoundTime = TimeSpan.FromSeconds(5);

    /// <summary>How long a squad trades shots before it thinks of going round.</summary>
    private static readonly TimeSpan FlankAfter = TimeSpan.FromSeconds(6);

    /// <summary>How long a squad still in a fight has nobody in sight before its leader says where they were last.</summary>
    private static readonly TimeSpan LostAfter = TimeSpan.FromSeconds(4);

    /// <summary>How far to the side of the enemy a flanking team goes, in tiles.</summary>
    private const float FlankReach = 7f;

    /// <summary>How near its objective a squad's middle must be to have arrived, in tiles.</summary>
    private const float ArriveRange = 3.5f;

    private void Think(Entity<WGSquadComponent> squad, TimeSpan now)
    {
        var comp = squad.Comp;
        comp.Members.RemoveAll(uid => TerminatingOrDeleted(uid) || CompOrNull<WGSquadMemberComponent>(uid)?.Squad != squad.Owner);
        var men = Standing(comp);
        if (men.Count == 0)
        {
            var wiped = new WGSquadWipedEvent(squad);
            RaiseLocalEvent(squad, ref wiped, true);
            QueueDel(squad);
            return;
        }

        var xform = Transform(men[0]);
        if ((xform.GridUid ?? xform.MapUid) is not { } ground)
            return;

        Lead(squad, men);
        var spotted = Look(squad, men, now);
        var seen = comp.EnemiesSeen > 0;
        var fighting = seen || comp.ContactAt is { } contact && now - contact < ContactMemory;

        // Enough of them down, with the enemy still at it: break off.
        var lost = comp.Strength - men.Count;
        var left = comp.Strength - comp.BrokeAt;
        if (comp.Order != WGSquadOrder.Withdraw && comp.Strength > 1 && fighting && left > 0
            && lost - comp.BrokeAt >= MathF.Ceiling(left * comp.Nerve))
        {
            comp.BrokeAt = lost;
            comp.Order = WGSquadOrder.Withdraw;
            SetPosture(squad, WGSquadPosture.Withdrawing);
            Bark(squad, comp.Leader, "fallback", true, ("down", lost), ("up", men.Count));
        }

        switch (comp.Posture)
        {
            case WGSquadPosture.Calm:
                if (seen)
                {
                    SetPosture(squad, WGSquadPosture.Contact);
                    comp.Flanked = false;
                    // Whoever was running somewhere stops to fight.
                    foreach (var uid in men)
                    {
                        Release(uid);
                    }

                    CallContact(squad, men, spotted);
                    break;
                }

                CarryOut(squad, men, ground);
                break;

            case WGSquadPosture.Contact:
                if (!fighting)
                {
                    SetPosture(squad, WGSquadPosture.Calm);
                    comp.Called = 0;
                    comp.LostAt = null;
                    Bark(squad, comp.Leader, "clear", false, ("up", men.Count), ("down", comp.Strength - men.Count));
                    break;
                }

                Report(squad, men, seen, now);
                if (comp.Order == WGSquadOrder.Withdraw)
                {
                    SetPosture(squad, WGSquadPosture.Withdrawing);
                    break;
                }

                if (comp.Order == WGSquadOrder.Assault && comp.Objective != null && !comp.Arrived)
                {
                    SetPosture(squad, WGSquadPosture.Bounding);
                    comp.NextBound = now;
                    break;
                }

                // Held up by no more than it can handle: one team goes round. A squad holding its posts stays in them.
                if (!comp.Flanked && comp.Order != WGSquadOrder.Hold && comp.EnemyKnown && men.Count >= 4
                    && comp.EnemiesSeen <= men.Count && now - comp.PostureSince > FlankAfter
                    && _random.Prob(comp.Aggression * 0.3f))
                    Flank(squad, men, ground);
                break;

            case WGSquadPosture.Bounding:
                Bound(squad, men, ground, now, fighting);
                break;

            case WGSquadPosture.Flanking:
                var round = men.FindAll(uid => Comp<WGSquadMemberComponent>(uid).Team == 1);
                if (round.Count == 0 || round.TrueForAll(There) || now - comp.PostureSince > TimeSpan.FromSeconds(14))
                {
                    foreach (var uid in round)
                    {
                        Release(uid);
                    }

                    comp.Flanked = true;
                    SetPosture(squad, WGSquadPosture.Contact);
                }

                break;

            case WGSquadPosture.Withdrawing:
                Withdraw(squad, men, ground, now);
                break;
        }

        Chatter(squad, men, now);
    }

    /// <summary>Keeps a living leader: the next man takes over when the leader falls, and says so.</summary>
    private void Lead(Entity<WGSquadComponent> squad, List<EntityUid> men)
    {
        if (squad.Comp.Leader is { } leader && men.Contains(leader))
            return;

        var had = squad.Comp.Leader != null;
        squad.Comp.Leader = men[0];
        if (had && men.Count > 1)
            Bark(squad, men[0], "command", force: true);
    }

    /// <summary>
    /// Counts the enemies the squad's men can see and calls kills. Returns the first man with an enemy in sight and
    /// that enemy.
    /// </summary>
    private (EntityUid Man, EntityUid Enemy)? Look(Entity<WGSquadComponent> squad, List<EntityUid> men, TimeSpan now)
    {
        var comp = squad.Comp;
        var enemies = new HashSet<EntityUid>();
        var sum = Vector2.Zero;
        (EntityUid, EntityUid)? first = null;
        foreach (var uid in men)
        {
            var member = Comp<WGSquadMemberComponent>(uid);
            var target = _senses.Sense(uid) is { HostileVisible: true } ? _weapons.PickTarget(uid) : null;
            if (member.LastTarget is { } last && last != target)
            {
                if (TerminatingOrDeleted(last) || !_mobs.IsAlive(last))
                {
                    Bark(squad, uid, "kill", false, ("left", Math.Max(0, comp.EnemiesSeen - 1)));
                    member.LastTarget = null;
                }
            }

            if (target is not { } enemy)
                continue;

            member.LastTarget = enemy;
            first ??= (uid, enemy);
            if (enemies.Add(enemy))
                sum += _transform.GetWorldPosition(enemy);
        }

        comp.EnemiesSeen = enemies.Count;
        if (enemies.Count > 0)
        {
            comp.EnemyAt = sum / enemies.Count;
            comp.EnemyKnown = true;
            comp.ContactAt = now;
        }

        return first;
    }

    /// <summary>The first sight of the enemy: who saw him says what and which way.</summary>
    private void CallContact(Entity<WGSquadComponent> squad, List<EntityUid> men, (EntityUid Man, EntityUid Enemy)? spotted)
    {
        if (spotted is not { } sighting)
            return;

        var comp = squad.Comp;
        var bearing = _transform.GetWorldPosition(sighting.Enemy) - Centre(men);
        var kind = HasComp<ActorComponent>(sighting.Enemy) ? "contact-player" : "contact";
        // Someone who has killed their men is called by what they wear.
        var wearing = KillsBy(sighting.Enemy) > 0 ? Wearing(sighting.Enemy) : null;
        if (wearing != null)
            kind = "contact-marked";

        comp.Called = Math.Max(1, comp.EnemiesSeen);
        comp.LostAt = null;
        // Which way, how many and how far, to the nearest five metres: what he says is what he sees.
        Bark(squad, sighting.Man, kind, false, ("direction", Bearing(bearing)), ("count", comp.Called),
            ("range", Math.Max(5, (int) MathF.Round(bearing.Length() / 5f) * 5)),
            ("wearing", wearing ?? string.Empty), ("kills", KillsBy(sighting.Enemy)));

        // The leader says what the squad will do about it, and it is what the squad then does.
        if (comp.Leader is { } leader && leader != sighting.Man)
        {
            Reply(squad, leader, comp.Order switch
            {
                WGSquadOrder.Hold => "orders-hold",
                WGSquadOrder.Assault => "orders-assault",
                WGSquadOrder.Withdraw => "orders-withdraw",
                _ => "orders-move",
            }, 1.6f);
        }
    }

    /// <summary>A compass word for a direction, as the lines say it.</summary>
    private string Bearing(Vector2 direction)
    {
        return Loc.GetString($"wg-squad-direction-{direction.GetDir().ToString().ToLowerInvariant()}");
    }

    /// <summary>
    /// What a squad in contact says as the fight changes: more than were called, too many, or nobody in sight any
    /// longer.
    /// </summary>
    private void Report(Entity<WGSquadComponent> squad, List<EntityUid> men, bool seen, TimeSpan now)
    {
        var comp = squad.Comp;
        if (seen)
        {
            comp.LostAt = null;
            if (comp.EnemiesSeen <= comp.Called)
                return;

            var kind = comp.EnemiesSeen > men.Count ? "outnumbered" : "more";
            if (Bark(squad, _random.Pick(men), kind, false, ("count", comp.EnemiesSeen), ("ours", men.Count)))
                comp.Called = comp.EnemiesSeen;
            return;
        }

        comp.LostAt ??= now;
        if (comp.EnemyKnown && now - comp.LostAt > LostAfter)
            Bark(squad, comp.Leader, "lost", false, ("direction", Bearing(comp.EnemyAt - Centre(men))));
    }

    /// <summary>With no enemy about, the order itself: stand at the posts, or go to the objective together.</summary>
    private void CarryOut(Entity<WGSquadComponent> squad, List<EntityUid> men, EntityUid ground)
    {
        var comp = squad.Comp;
        switch (comp.Order)
        {
            case WGSquadOrder.Hold:
                for (var i = 0; i < men.Count; i++)
                {
                    Release(men[i]);
                    if (comp.Posts.Count > 0)
                        Post(men[i], comp.Posts[i % comp.Posts.Count]);
                }

                break;

            case WGSquadOrder.Move:
            case WGSquadOrder.Assault:
                if (comp.Objective is not { } objective || comp.Arrived)
                    break;

                var target = _transform.ToMapCoordinates(objective).Position;
                if ((Centre(men) - target).Length() <= ArriveRange)
                {
                    Arrive(squad, men, ground, target);
                    break;
                }

                for (var i = 0; i < men.Count; i++)
                {
                    Send(men[i], Footing(ground, target + Slot(i)), 20f);
                }

                break;

            case WGSquadOrder.Withdraw:
                SetPosture(squad, WGSquadPosture.Withdrawing);
                break;
        }
    }

    /// <summary>The objective is reached: the squad holds it, at the posts it was given or where it stands.</summary>
    private void Arrive(Entity<WGSquadComponent> squad, List<EntityUid> men, EntityUid ground, Vector2 target)
    {
        var comp = squad.Comp;
        comp.Arrived = true;
        comp.Order = WGSquadOrder.Hold;
        if (comp.Posts.Count == 0)
        {
            for (var i = 0; i < men.Count; i++)
            {
                comp.Posts.Add(Footing(ground, target + Slot(i)));
            }
        }

        foreach (var uid in men)
        {
            Release(uid);
        }

        Bark(squad, comp.Leader, "arrived");
        var arrived = new WGSquadArrivedEvent(squad);
        RaiseLocalEvent(squad, ref arrived, true);
    }

    /// <summary>
    /// Bounding overwatch: one fire team runs a bound toward the objective while the other covers, then they change
    /// over.
    /// </summary>
    private void Bound(Entity<WGSquadComponent> squad, List<EntityUid> men, EntityUid ground, TimeSpan now, bool fighting)
    {
        var comp = squad.Comp;
        if (comp.Objective is not { } objective || comp.Order != WGSquadOrder.Assault)
        {
            SetPosture(squad, WGSquadPosture.Contact);
            return;
        }

        if (!fighting)
        {
            SetPosture(squad, WGSquadPosture.Calm);
            return;
        }

        var target = _transform.ToMapCoordinates(objective).Position;
        if ((Centre(men) - target).Length() <= ArriveRange)
        {
            Arrive(squad, men, ground, target);
            SetPosture(squad, WGSquadPosture.Contact);
            return;
        }

        var moving = men.FindAll(uid => Comp<WGSquadMemberComponent>(uid).Team == comp.MovingTeam);
        if (now < comp.NextBound && moving.Count > 0 && !moving.TrueForAll(There))
            return;

        // Change over: the team that ran goes to ground where it is, the other gets up.
        foreach (var uid in moving)
        {
            Release(uid);
        }

        comp.MovingTeam = 1 - comp.MovingTeam;
        var next = men.FindAll(uid => Comp<WGSquadMemberComponent>(uid).Team == comp.MovingTeam);
        var covering = men.FindAll(uid => Comp<WGSquadMemberComponent>(uid).Team != comp.MovingTeam);
        // One team left: it goes alone, in short rushes.
        if (next.Count == 0)
            (next, covering) = (covering, next);

        var from = Centre(next);
        var way = target - from;
        var reach = MathF.Min(comp.BoundLength, way.Length());
        way = way.Length() < 0.01f ? Vector2.UnitY : Vector2.Normalize(way);
        var across = new Vector2(-way.Y, way.X);
        for (var i = 0; i < next.Count; i++)
        {
            var spread = (i - (next.Count - 1) / 2f) * 1.4f;
            Send(next[i], Footing(ground, from + way * reach + across * spread), (float) BoundTime.TotalSeconds + 1f);
        }

        comp.NextBound = now + BoundTime;
        if (Bark(squad, next[0], "moving") && covering.Count > 0)
            Reply(squad, _random.Pick(covering), "covering", 0.8f);
    }

    /// <summary>Sends the second fire team round the enemy's side while the first keeps him busy.</summary>
    private void Flank(Entity<WGSquadComponent> squad, List<EntityUid> men, EntityUid ground)
    {
        var comp = squad.Comp;
        var round = men.FindAll(uid => Comp<WGSquadMemberComponent>(uid).Team == 1);
        if (round.Count < 2)
            return;

        var way = comp.EnemyAt - Centre(men);
        if (way.Length() < 2f)
            return;

        way = Vector2.Normalize(way);
        var left = _random.Prob(0.5f);
        var across = left ? new Vector2(-way.Y, way.X) : new Vector2(way.Y, -way.X);
        var point = comp.EnemyAt + across * FlankReach - way * 1.5f;
        for (var i = 0; i < round.Count; i++)
        {
            Send(round[i], Footing(ground, point + Slot(i)), 14f);
        }

        SetPosture(squad, WGSquadPosture.Flanking);
        if (Bark(squad, round[0], left ? "flank-left" : "flank-right"))
        {
            var holding = men.FindAll(uid => Comp<WGSquadMemberComponent>(uid).Team == 0);
            if (holding.Count > 0)
                Reply(squad, _random.Pick(holding), "covering", 0.9f);
        }
    }

    /// <summary>Runs for the rally point; once there, or after half a minute of trying, the squad holds what it has.</summary>
    private void Withdraw(Entity<WGSquadComponent> squad, List<EntityUid> men, EntityUid ground, TimeSpan now)
    {
        var comp = squad.Comp;
        Vector2? rally = comp.Rally is { } set ? _transform.ToMapCoordinates(set).Position : null;
        // With nowhere named, straight away from whoever is shooting.
        if (rally == null && comp.EnemyKnown)
        {
            var away = Centre(men) - comp.EnemyAt;
            rally = Centre(men) + (away.Length() < 0.01f ? Vector2.UnitY : Vector2.Normalize(away)) * 18f;
        }

        if (rally is { } point && now - comp.PostureSince < TimeSpan.FromSeconds(30))
        {
            for (var i = 0; i < men.Count; i++)
            {
                Send(men[i], Footing(ground, point + Slot(i)), 20f, 2f);
            }

            if (!men.TrueForAll(There) || (Centre(men) - point).Length() > 5f)
                return;
        }

        comp.Posts.Clear();
        for (var i = 0; i < men.Count; i++)
        {
            Release(men[i]);
            comp.Posts.Add(Footing(ground, (rally ?? Centre(men)) + Slot(i)));
        }

        comp.Order = WGSquadOrder.Hold;
        SetPosture(squad, WGSquadPosture.Calm);
        var withdrew = new WGSquadWithdrewEvent(squad);
        RaiseLocalEvent(squad, ref withdrew, true);
    }

    /// <summary>Makes a spot a man's post: where his own brain keeps him, and brings him back to after a fight.</summary>
    private void Post(EntityUid uid, EntityCoordinates post)
    {
        if (!TryComp<WGCrewComponent>(uid, out var crew))
            return;

        if (crew.Post is { } old && old.TryDistance(EntityManager, post, out var moved) && moved < 0.4f)
            return;

        crew.Post = post;
        crew.PostReached = false;
        _crew.Apply((uid, crew));
    }

    /// <summary>Where the nth man stands round a point: the point itself, then a ring round it.</summary>
    private static Vector2 Slot(int index)
    {
        if (index == 0)
            return Vector2.Zero;

        var angle = (index - 1) * MathF.Tau / 6f;
        var ring = 1.3f * (1 + (index - 1) / 6);
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * ring;
    }
}
