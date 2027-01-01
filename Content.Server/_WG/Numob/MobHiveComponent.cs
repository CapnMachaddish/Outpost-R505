using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>Makes the mob one body of a hive: one mind for every body of its group (<see cref="MobGroupKey"/>).</summary>
[RegisterComponent]
public sealed partial class MobHiveComponent : Component
{
    /// <summary>Bodies the hive sends at one hostile, counting bodies already fighting it.</summary>
    [DataField]
    public int BodiesPerHostile = 2;

    /// <summary>Extra bodies sent at a hostile that carries a gun.</summary>
    [DataField]
    public int GunBonus = 1;

    /// <summary>Most bodies the hive has fighting or sent at once.</summary>
    [DataField]
    public int MaxCommitted = 6;

    /// <summary>Most share of the hive's live bodies fighting or sent at once. At least one may always go.</summary>
    [DataField]
    public float MaxShare = 0.4f;

    /// <summary>Hurt share past which a fighting body is pulled back, if a fresh body can take its place.</summary>
    [DataField]
    public float WithdrawHurt = 0.6f;

    /// <summary>
    /// Share of its most bodies the hive can lose before every body pulls back and it turns to ambush.
    /// </summary>
    [DataField]
    public float WithdrawShare = 0.6f;

    /// <summary>How long the whole hive pulls back before it turns to ambush.</summary>
    [DataField]
    public TimeSpan RetreatTime = TimeSpan.FromSeconds(20);

    /// <summary>
    /// How long the hive stays in ambush before it hunts again with the bodies it has left, once it knows of no
    /// hostile. 0 keeps it in ambush for good.
    /// </summary>
    [DataField]
    public TimeSpan AmbushTime;

    /// <summary>How long the hive remembers a hostile no body sees.</summary>
    [DataField]
    public TimeSpan Memory = TimeSpan.FromSeconds(15);

    /// <summary>How long the hive remembers where it last fought, to send scouts there.</summary>
    [DataField]
    public TimeSpan TrailTime = TimeSpan.FromSeconds(60);

    /// <summary>Bodies sent to look where the hive last fought.</summary>
    [DataField]
    public int Scouts = 2;

    /// <summary>The hive the body belongs to, or zero.</summary>
    [ViewVariables]
    public int Hive;

    /// <summary>The hostile the hive sent this body at.</summary>
    [ViewVariables]
    public EntityUid? SentAt;

    /// <summary>Until when this body scouts a position for the hive.</summary>
    [ViewVariables]
    public TimeSpan ScoutUntil;

    /// <summary>The body is pulled back to spare it.</summary>
    [ViewVariables]
    public bool Withdrawing;
}

/// <summary>What a hive does as a whole.</summary>
public enum MobHiveMode : byte
{
    /// <summary>Sends bodies at what it knows.</summary>
    Hunt,

    /// <summary>Every body pulls back.</summary>
    Retreat,

    /// <summary>Sends nobody. Bodies fight only what they see.</summary>
    Ambush,
}

/// <summary>A hostile the hive knows of.</summary>
public sealed class MobHiveHostile : MobGroupHostile
{
    /// <summary>Whether it carries a gun.</summary>
    public bool Gun;

    public override void Seen(MobKnownHostile entry, TimeSpan now)
    {
        base.Seen(entry, now);
        Gun = entry.Weapon == MobThreatWeapon.Gun;
    }
}

/// <summary>One hive: the hive bodies of one group (<see cref="MobGroupKey"/>).</summary>
public sealed class MobHive : MobGroupState<MobHiveHostile>
{
    /// <summary>What the hive does as a whole.</summary>
    public MobHiveMode Mode;

    /// <summary>When the retreat ends.</summary>
    public TimeSpan ModeUntil;

    /// <summary>A sound or a glimpse a held body had, for one scout to check.</summary>
    public EntityCoordinates Lead = EntityCoordinates.Invalid;

    /// <summary>When the lead came in.</summary>
    public TimeSpan LeadAt;

    /// <summary>Where the hive last fought.</summary>
    public EntityCoordinates Trail = EntityCoordinates.Invalid;

    /// <summary>Until when scouts may be sent to the trail.</summary>
    public TimeSpan TrailUntil;

    /// <summary>Scouts were already sent to the current trail.</summary>
    public bool TrailSent;

    /// <summary>Bodies fighting or sent on the last update, for the overlay.</summary>
    public int Committed;
}

/// <summary>
/// The hive-wide settings, combined from every body's own: the whole hive pulls back by the lowest
/// <see cref="MobHiveComponent.WithdrawShare"/> and for the longest <see cref="MobHiveComponent.RetreatTime"/> and
/// <see cref="MobHiveComponent.AmbushTime"/>; the rest
/// are the bodies' mean.
/// </summary>
public struct MobHiveSettings : IMobGroupSettings<MobHiveComponent>
{
    public int BodiesPerHostile;
    public int GunBonus;
    public int MaxCommitted;
    public int Scouts;
    public float MaxShare;
    public float WithdrawShare;
    public TimeSpan RetreatTime;
    public TimeSpan AmbushTime;
    public TimeSpan Memory;
    public TimeSpan TrailTime;

    private float _bodies;
    private float _gunBonus;
    private float _maxCommitted;
    private float _scouts;
    private float _memory;
    private float _trail;

    /// <summary>The start of a fold: nothing yet, and no withdraw share to undercut.</summary>
    public static MobHiveSettings Seed => new() { WithdrawShare = float.MaxValue };

    public void Fold(MobHiveComponent body)
    {
        WithdrawShare = MathF.Min(WithdrawShare, body.WithdrawShare);
        if (body.RetreatTime > RetreatTime)
            RetreatTime = body.RetreatTime;

        if (body.AmbushTime > AmbushTime)
            AmbushTime = body.AmbushTime;

        _bodies += body.BodiesPerHostile;
        _gunBonus += body.GunBonus;
        _maxCommitted += body.MaxCommitted;
        _scouts += body.Scouts;
        MaxShare += body.MaxShare;
        _memory += (float) body.Memory.TotalSeconds;
        _trail += (float) body.TrailTime.TotalSeconds;
    }

    public void Finish(int count)
    {
        BodiesPerHostile = (int) MathF.Round(_bodies / count);
        GunBonus = (int) MathF.Round(_gunBonus / count);
        MaxCommitted = (int) MathF.Round(_maxCommitted / count);
        Scouts = (int) MathF.Round(_scouts / count);
        MaxShare /= count;
        Memory = TimeSpan.FromSeconds(_memory / count);
        TrailTime = TimeSpan.FromSeconds(_trail / count);
    }
}
