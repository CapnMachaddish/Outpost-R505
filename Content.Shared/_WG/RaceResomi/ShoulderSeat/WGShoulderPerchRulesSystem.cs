using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared._WG.CharacterSize;
using Content.Shared.Buckle.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Pulling.Events;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceResomi.ShoulderSeat;

/// <summary>
/// What someone on a shoulder can't do, and who a shot at the pair hits. A shot aimed at the rider hits the rider, and
/// any other hits the carrier, so neither covers the other.
/// </summary>
public sealed partial class WGShoulderPerchRulesSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedCharacterSizeSystem _rides = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly TimeSpan NoticeWait = TimeSpan.FromSeconds(3);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShoulderPerchComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<WGShoulderPerchComponent, ShotAttemptedEvent>(OnShoot);
        SubscribeLocalEvent<WGShoulderPerchComponent, ThrowAttemptEvent>(OnThrow);
        SubscribeLocalEvent<WGShoulderPerchComponent, StartPullAttemptEvent>(OnPull);

        SubscribeLocalEvent<WGShoulderPerchComponent, PreventCollideEvent>(OnRiderCollide);
        SubscribeLocalEvent<WGShoulderRideComponent, PreventCollideEvent>(OnCarrierCollide);
    }

    /// <summary>Whether someone sits on another's shoulder now, and whose.</summary>
    public bool IsPerched(EntityUid uid, [NotNullWhen(true)] out EntityUid? carrier)
    {
        carrier = CompOrNull<BuckleComponent>(uid)?.BuckledTo;
        return carrier != null && HasComp<WGShoulderPerchComponent>(uid) && HasComp<WGShoulderRideComponent>(carrier);
    }

    private void OnAttack(Entity<WGShoulderPerchComponent> ent, ref AttackAttemptEvent args)
    {
        if (Refuses(ent))
            args.Cancel();
    }

    private void OnShoot(Entity<WGShoulderPerchComponent> ent, ref ShotAttemptedEvent args)
    {
        if (Refuses(ent))
            args.Cancel();
    }

    private void OnThrow(Entity<WGShoulderPerchComponent> ent, ref ThrowAttemptEvent args)
    {
        if (Refuses(ent))
            args.Cancel();
    }

    private void OnPull(Entity<WGShoulderPerchComponent> ent, ref StartPullAttemptEvent args)
    {
        if (Refuses(ent))
            args.Cancel();
    }

    private bool Refuses(Entity<WGShoulderPerchComponent> ent)
    {
        if (!IsPerched(ent, out _))
            return false;

        if (_timing.IsFirstTimePredicted && _timing.CurTime >= ent.Comp.NextNotice)
        {
            ent.Comp.NextNotice = _timing.CurTime + NoticeWait;
            _popup.PopupClient(Loc.GetString("wg-resomi-seat-no-fighting"), ent, ent);
        }

        return true;
    }

    private void OnRiderCollide(Entity<WGShoulderPerchComponent> ent, ref PreventCollideEvent args)
    {
        if (args.Cancelled || !IsPerched(ent, out var carrier))
            return;

        if (TryComp<ProjectileComponent>(args.OtherEntity, out var shot))
            args.Cancelled = shot.Shooter == carrier || TargetOf(args.OtherEntity) != ent.Owner;
        else if (TryComp<ThrownItemComponent>(args.OtherEntity, out var thrown) && thrown.Thrower == carrier)
            args.Cancelled = true;
    }

    private void OnCarrierCollide(Entity<WGShoulderRideComponent> ent, ref PreventCollideEvent args)
    {
        if (!args.Cancelled && TargetOf(args.OtherEntity) is { } target && IsPerched(target, out var carrier) && carrier == ent.Owner)
            args.Cancelled = true;
    }

    private EntityUid? TargetOf(EntityUid shot)
    {
        return TryComp<TargetedProjectileComponent>(shot, out var aimed) ? aimed.Target : null;
    }

    /// <summary>
    /// What a beam can hit, in the same order: never the one riding on its shooter or carrying them, and of any other pair
    /// only the one it is meant for. Of a pair that wasn't aimed at, that is the carrier.
    /// </summary>
    public IEnumerable<RayCastResults> SiftBeam(IEnumerable<RayCastResults> hits, EntityUid shooter, EntityUid? target)
    {
        var sifted = hits.Where(hit => !_rides.AreRiding(shooter, hit.HitEntity)).ToList();
        for (var i = sifted.Count - 1; i >= 0; i--)
        {
            var rider = sifted[i].HitEntity;
            if (!IsPerched(rider, out var carrier))
                continue;

            var under = sifted.FindIndex(hit => hit.HitEntity == carrier);
            if (under < 0)
                continue;

            var spared = rider == target ? under : i;
            sifted.RemoveAt(spared);
            i = Math.Min(i, sifted.Count);
        }

        return sifted;
    }
}
