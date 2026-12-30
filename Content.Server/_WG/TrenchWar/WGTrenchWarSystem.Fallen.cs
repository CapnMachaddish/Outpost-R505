using System.Linq;
using Content.Server._WG.NpcSquads;
using Content.Shared._WG.TrenchWar;
using Content.Shared.Movement.Pulling.Components;

namespace Content.Server._WG.TrenchWar;

/// <summary>
/// The war's dead: a soldier lies where he fell a while, then sinks with the kit beside him; far from every player he
/// is removed at once.
/// </summary>
public sealed partial class WGTrenchWarSystem
{
    private List<EntityUid> _soldiers = new();

    /// <summary>Looks to every soldier of a ground who is dead or has no squad left.</summary>
    private void Fallen(EntityUid ground, WGTrenchWarComponent war, TimeSpan now)
    {
        _soldiers.Clear();
        var query = EntityQueryEnumerator<WGTrenchSoldierComponent>();
        while (query.MoveNext(out var uid, out var soldier))
        {
            if (soldier.Ground == ground)
                _soldiers.Add(uid);
        }

        foreach (var uid in _soldiers)
        {
            var soldier = Comp<WGTrenchSoldierComponent>(uid);
            var xform = Transform(uid);
            // Only a man on the ground itself is the mud's: aboard a ship, in a bag or on a bed he is someone's.
            if (xform.ParentUid != ground)
            {
                LetGo(uid, soldier);
                continue;
            }

            var dead = _mobs.IsDead(uid);
            var squadless = !TryComp<WGSquadMemberComponent>(uid, out var member) || TerminatingOrDeleted(member.Squad);
            if ((dead || squadless) && NearestPlayer(_transform.GetWorldPosition(xform)) >= war.Forget)
            {
                Discharge(uid, war);
                continue;
            }

            if (!dead || CompOrNull<PullableComponent>(uid)?.BeingPulled == true)
            {
                LetGo(uid, soldier);
                continue;
            }

            soldier.Fell ??= now;
            if (soldier.Gone is not { } gone)
            {
                if (now < soldier.Fell + TimeSpan.FromSeconds(war.SinkAfter))
                    continue;

                soldier.Gone = now + TimeSpan.FromSeconds(war.SinkTime);
                Sink(uid, now, war.SinkTime);
                foreach (var item in Loose(uid, soldier, war))
                {
                    Sink(item, now, war.SinkTime);
                    soldier.Sinking.Add(item);
                }

                continue;
            }

            if (now >= gone)
            {
                Discharge(uid, war);
                continue;
            }

            // Anything picked up out of the mud while it sinks is the finder's.
            soldier.Sinking.RemoveAll(item =>
            {
                if (TerminatingOrDeleted(item))
                    return true;

                if (Transform(item).ParentUid == ground)
                    return false;

                RemComp<WGMudSinkingComponent>(item);
                return true;
            });
        }
    }

    /// <summary>Whether the mud has begun to take something.</summary>
    public bool IsSinking(EntityUid uid) => HasComp<WGMudSinkingComponent>(uid);

    private void Sink(EntityUid uid, TimeSpan now, float seconds)
    {
        var sinking = EnsureComp<WGMudSinkingComponent>(uid);
        sinking.Start = now;
        sinking.Duration = seconds;
        Dirty(uid, sinking);
    }

    /// <summary>The mud lets go of a man who is no longer its to take, and the wait starts over.</summary>
    private void LetGo(EntityUid uid, WGTrenchSoldierComponent soldier)
    {
        soldier.Fell = null;
        if (soldier.Gone == null)
            return;

        soldier.Gone = null;
        RemComp<WGMudSinkingComponent>(uid);
        foreach (var item in soldier.Sinking)
        {
            if (!TerminatingOrDeleted(item))
                RemComp<WGMudSinkingComponent>(item);
        }

        soldier.Sinking.Clear();
    }

    /// <summary>What a soldier was issued that now lies loose on the ground beside him.</summary>
    private List<EntityUid> Loose(EntityUid uid, WGTrenchSoldierComponent soldier, WGTrenchWarComponent war)
    {
        var at = _transform.GetWorldPosition(uid);
        return soldier.Kit.Where(item => !TerminatingOrDeleted(item) && Transform(item).ParentUid == soldier.Ground
            && (_transform.GetWorldPosition(item) - at).Length() <= war.SinkReach).ToList();
    }

    /// <summary>Takes a soldier off the field, with whatever of his kit lies loose beside him.</summary>
    private void Discharge(EntityUid uid, WGTrenchWarComponent war)
    {
        if (TryComp<WGTrenchSoldierComponent>(uid, out var soldier))
        {
            var loose = Loose(uid, soldier, war);
            foreach (var item in soldier.Sinking)
            {
                if (!TerminatingOrDeleted(item) && !loose.Contains(item))
                    RemComp<WGMudSinkingComponent>(item);
            }

            foreach (var item in loose)
            {
                QueueDel(item);
            }
        }

        QueueDel(uid);
    }
}
