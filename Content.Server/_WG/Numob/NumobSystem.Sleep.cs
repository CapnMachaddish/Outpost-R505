using System.Diagnostics.CodeAnalysis;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Shared.NPC;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

public sealed partial class NumobSystem
{
    /// <summary>What numobs with no player near do (<c>wg.npc.numob_idle_mode</c>).</summary>
    private enum IdleMode : byte
    {
        Sleep,
        LowPower,
        FullPower,
    }

    private IdleMode _idleMode = IdleMode.Sleep;
    private int _lowPowerBudget;
    private int _thinks;
    private GameTick _thinksTick;

    /// <summary>Reads <c>wg.npc.numob_idle_mode</c>: <c>lowpower</c>, <c>sleep</c> or <c>fullpower</c>.</summary>
    private void SetIdleMode(string mode)
    {
        switch (mode.Trim().ToLowerInvariant())
        {
            case "sleep":
                _idleMode = IdleMode.Sleep;
                break;
            case "lowpower":
                _idleMode = IdleMode.LowPower;
                break;
            case "fullpower":
                _idleMode = IdleMode.FullPower;
                break;
            default:
                base.Log.Warning($"Unknown wg.npc.numob_idle_mode '{mode}', using lowpower.");
                _idleMode = IdleMode.LowPower;
                break;
        }
    }

    /// <summary>
    /// Sleep idle mobs, pace off-screen chores and keep urgent work at full rate.
    /// </summary>
    public bool KeepAwake(EntityUid uid, bool playerNear, bool unhurried = false)
    {
        if (!Running || !TryComp<MobSensesComponent>(uid, out var senses))
            return playerNear || unhurried;

        var now = _timing.CurTime;
        // Full power: no numob sleeps or goes into low energy, player near or not.
        if (_idleMode == IdleMode.FullPower)
        {
            senses.LowEnergy = false;
            return true;
        }

        if (playerNear)
        {
            if (senses.LowEnergy)
            {
                senses.NextSense = now;
                if (TryComp<HTNComponent>(uid, out var htn))
                    _htn.Replan(htn);
            }
            senses.PlayerNearAt = now;
            senses.LowEnergy = false;
            return true;
        }

        // Asleep off a grid it would drift on for ever, so it stays awake until it is back inside its leash.
        var xform = Transform(uid);
        var adrift = xform.GridUid == null && !IsInsideLeash(uid, null, _transform.GetMapCoordinates(uid, xform));
        var lingering = senses.PlayerNearAt > TimeSpan.Zero && now - senses.PlayerNearAt <= senses.AwakeLinger;
        var urgent = senses.Hostile != null || now < senses.ThreatUntil || now < senses.AlertUntil
            || now < senses.HarmedUntil || CompOrNull<MobAidComponent>(uid)?.Patient != null
            || CompOrNull<MobRescueComponent>(uid)?.Body != null;
        if (adrift || urgent || (_idleMode == IdleMode.LowPower || lingering) && IsBusy(uid, senses))
        {
            senses.LowEnergy = false;
            return true;
        }

        if (_idleMode == IdleMode.Sleep && !unhurried)
        {
            senses.LowEnergy = false;
            return false;
        }

        if (!senses.LowEnergy)
        {
            senses.LowEnergy = true;
            senses.LastThink = now;
            // Spread over the interval by entity id, so mobs that went quiet together do not think on one tick.
            senses.NextThink = now + senses.LowEnergyThink * ((uid.Id & 15) / 16f);
        }

        return true;
    }

    /// <summary>
    /// Whether the mob in low energy is still steering at a spot it has reached, at most once per
    /// <see cref="ArrivedThinkGap"/>, so the step that ends the walk runs and the steering stops.
    /// </summary>
    private bool Arrived(EntityUid uid, MobSensesComponent senses, TimeSpan now)
    {
        return now - senses.LastThink >= ArrivedThinkGap
            && TryComp<NPCSteeringComponent>(uid, out var steering)
            && steering.Status == SteeringStatus.InRange;
    }

    /// <summary>
    /// Whether the mob thinks this tick, and how much time the think covers. A mob not in low energy thinks every
    /// tick. One in low energy thinks once per <see cref="MobSensesComponent.LowEnergyThink"/> and is given the time
    /// since its last think, so its waits and cooldowns keep real time. At most the low power budget of such thinks
    /// start in one tick, and the rest wait for a later one. A hostile, a threat or an alert ends low energy at once.
    /// A forced replan makes the next think due once its sense pass is in, and an arrived walk after
    /// <see cref="ArrivedThinkGap"/>. The answer is the same for every caller within a tick.
    /// </summary>
    public bool Thinks(EntityUid uid, float frameTime, out float elapsed)
    {
        elapsed = frameTime;
        if (!_sensesQuery.TryComp(uid, out var senses) || !senses.LowEnergy)
            return true;

        var tick = _timing.CurTick;
        if (senses.ThinkTick == tick)
        {
            elapsed = senses.ThinkElapsed;
            return senses.ThinkGranted;
        }

        var now = _timing.CurTime;
        senses.ThinkTick = tick;
        senses.ThinkElapsed = frameTime;
        senses.ThinkGranted = true;
        if (_idleMode == IdleMode.FullPower || senses.Hostile != null || now < senses.ThreatUntil || now < senses.AlertUntil)
        {
            senses.LowEnergy = false;
            return true;
        }

        if (_thinksTick != tick)
        {
            _thinksTick = tick;
            _thinks = 0;
        }

        // A replan asked for is due once its fresh senses are in, and a walk that has arrived ends at once. The mob
        // stays in low energy.
        if (now < senses.NextThink && !(senses.Rethink && RethinkReady(senses, now)) && !Arrived(uid, senses, now)
            || _thinks >= _lowPowerBudget)
        {
            senses.ThinkGranted = false;
            return false;
        }

        _thinks++;
        elapsed = senses.ThinkElapsed = MathF.Max(frameTime, (float) (now - senses.LastThink).TotalSeconds);
        senses.LastThink = now;
        senses.NextThink = now + senses.LowEnergyThink;
        return true;
    }

    /// <summary>
    /// How long a numob check on the mob waits before it runs again: the given interval, times the mob's
    /// <see cref="MobSensesComponent.LowEnergySlowdown"/> while it is in low energy.
    /// </summary>
    public TimeSpan Pace(EntityUid uid, TimeSpan interval)
    {
        return _sensesQuery.TryComp(uid, out var senses) && senses.LowEnergy
            ? interval * Math.Max(1, senses.LowEnergySlowdown)
            : interval;
    }

    /// <inheritdoc cref="Pace(EntityUid, TimeSpan)"/>
    public float Pace(EntityUid uid, float seconds)
    {
        return _sensesQuery.TryComp(uid, out var senses) && senses.LowEnergy
            ? seconds * Math.Max(1, senses.LowEnergySlowdown)
            : seconds;
    }

    /// <summary>
    /// Whether a numob check that runs every tick skips the mob this tick: in low energy it runs on one tick in
    /// <see cref="MobSensesComponent.LowEnergySlowdown"/>, spread over the mobs by entity id.
    /// </summary>
    public bool Dozing(EntityUid uid)
    {
        if (!_sensesQuery.TryComp(uid, out var senses) || !senses.LowEnergy || senses.LowEnergySlowdown <= 1)
            return false;

        return (_timing.CurTick.Value + (uint) uid.Id) % (uint) senses.LowEnergySlowdown != 0;
    }

    /// <summary>
    /// Whether the mob is in low energy and how many ticks apart its steering may be
    /// (<see cref="MobSensesComponent.LowEnergySlowdown"/>).
    /// </summary>
    public bool InLowEnergy(EntityUid uid, [NotNullWhen(true)] out MobSensesComponent? senses)
    {
        return _sensesQuery.TryComp(uid, out senses) && senses.LowEnergy && senses.LowEnergySlowdown > 1;
    }

    /// <summary>
    /// Whether a group's own update skips this time: every awake member is in low energy, and it is not the turn of
    /// the first member.
    /// </summary>
    public bool Dozing(MobGroupState group)
    {
        if (group.Members.Count == 0)
            return false;

        foreach (var member in group.Members)
        {
            if (HasComp<ActiveNPCComponent>(member) && !(_sensesQuery.TryComp(member, out var senses) && senses.LowEnergy))
                return false;
        }

        return Dozing(group.Members[0]);
    }

    private bool IsBusy(EntityUid uid, MobSensesComponent senses)
    {
        var now = _timing.CurTime;
        if (now < senses.TenseUntil
            || TryComp<MobLootComponent>(uid, out var loot) && (loot.Body != null || loot.Item != null)
            || TryComp<MobAidComponent>(uid, out var aid) && aid.Seeking != null
            || TryComp<MobMoraleComponent>(uid, out var morale) && morale.State >= MobMoraleState.Flee
            || TryComp<MobWaryComponent>(uid, out var wary) && wary.State >= MobWaryState.Hold)
            return true;

        var xform = Transform(uid);
        return !IsInsideLeash(uid, xform.GridUid, _transform.GetMapCoordinates(uid, xform));
    }
}
