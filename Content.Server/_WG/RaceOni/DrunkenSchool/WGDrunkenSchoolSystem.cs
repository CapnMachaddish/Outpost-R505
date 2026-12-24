using System.Linq;
using Content.Server._WG.RaceOni.OpenHands;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.DrunkenSchool;
using Content.Shared._WG.RaceOni.Kata;
using Content.Shared._WG.RaceOni.OpenHands;
using Content.Shared._WG.RaceOni.TwoPalms;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceOni.DrunkenSchool;

/// <summary>Falling flat on purpose, and the trip from the floor that follows.</summary>
public sealed partial class WGDrunkenSchoolSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGKataSystem _kata = default!;
    [Dependency] private WGMoveRulesSystem _rules = default!;
    [Dependency] private WGPersonMoveSystem _move = default!;

    /// <summary>How long someone tripped is safe from the next trip or sweep.</summary>
    private static readonly TimeSpan Mercy = TimeSpan.FromSeconds(30);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHandSchoolsComponent, WGFellFlatEvent>(OnFell);
        SubscribeNetworkEvent<WGOniClickEvent>(OnClick);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WGFellFlatComponent>();
        while (query.MoveNext(out var uid, out var flat))
        {
            if (_timing.CurTime >= flat.Until)
                RemComp<WGFellFlatComponent>(uid);
        }
    }

    private void OnFell(Entity<WGHandSchoolsComponent> ent, ref WGFellFlatEvent args)
    {
        var flat = EnsureComp<WGFellFlatComponent>(ent);
        flat.Until = _timing.CurTime + flat.Down;
        _stun.TryKnockdown(ent, flat.Down, true);
        _popup.PopupEntity(Loc.GetString("wg-oni-drunken-fall", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
    }

    private void OnClick(WGOniClickEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } uid && TryComp<WGFellFlatComponent>(uid, out var flat))
            TryTrip((uid, flat));
    }

    /// <summary>Takes the feet out from under whoever is closest. A raised guard has them planted too well.</summary>
    public bool TryTrip(Entity<WGFellFlatComponent> ent)
    {
        if (!_standing.IsDown(ent) || HasComp<StunnedComponent>(ent))
            return false;

        var here = _transform.GetWorldPosition(ent);
        var closest = _lookup.GetEntitiesInRange<MobStateComponent>(Transform(ent).Coordinates, ent.Comp.Reach)
            .Where(other => other.Owner != ent.Owner && !_standing.IsDown(other) && _interaction.InRangeUnobstructed(ent.Owner, other.Owner, ent.Comp.Reach + 0.5f))
            .OrderBy(other => (_transform.GetWorldPosition(other) - here).LengthSquared())
            .Select(other => (EntityUid?) other.Owner)
            .FirstOrDefault();
        if (closest is not { } target)
            return false;

        // One try for every fall, whoever it was on.
        RemComp<WGFellFlatComponent>(ent);
        if (!_kata.IsFair(target, WGKataKind.Sweep) || !_rules.MayLayHandsOn(ent, target) || TryComp<WGMeleeCombatantComponent>(target, out var fighter) && fighter.Guarding
            || !_stun.TryKnockdown(target, ent.Comp.TripTime, true))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-drunken-miss", ("target", Identity.Entity(target, EntityManager))), ent, ent);
            return false;
        }

        _kata.Catch(target, WGKataKind.Sweep, Mercy);
        _move.Tell(target, ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-drunken-trip", ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(target, EntityManager))),
            target, PopupType.MediumCaution);
        return true;
    }
}
