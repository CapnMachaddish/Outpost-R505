using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.RaceOni.Breath;
using Content.Shared._WG.RaceOni.OpenHands;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Atmos.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.StatusEffect;
using Content.Shared.Stunnable;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.RaceOni.Breath;

/// <summary>
/// What a breath does by itself. On their feet it steadies the next heavy blow, on the floor it has them up at once, and
/// between two empty hands it is a clap that blows out fires and clears smoke.
/// </summary>
public sealed partial class WGLetBreathGoSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private WGOniBreathSystem _breath = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;
    [Dependency] private WGOpenHandsSystem _hands = default!;

    private const string KnockedDown = "KnockedDown";

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniBreathComponent, WGLetBreathGoActionEvent>(OnRelease);
        SubscribeLocalEvent<WGOniBreathComponent, WGBreathClapActionEvent>(OnClap);
    }

    private void OnRelease(Entity<WGOniBreathComponent> ent, ref WGLetBreathGoActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryRelease(ent);
    }

    private void OnClap(Entity<WGOniBreathComponent> ent, ref WGBreathClapActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryClap(ent);
    }

    /// <summary>Whether someone has a breath to let go now. Says so if not.</summary>
    private bool HasBreath(Entity<WGOniBreathComponent> ent)
    {
        if (_mobState.IsAlive(ent) && !HasComp<WGSittingStillComponent>(ent) && _breath.CanRelease(ent))
            return true;

        _popup.PopupEntity(Loc.GetString(ent.Comp.Count == 0 ? "wg-oni-breath-none" : "wg-oni-breath-not-yet"), ent, ent);
        return false;
    }

    /// <summary>Lets a breath go, for whichever of the two things it is good for now.</summary>
    public bool TryRelease(Entity<WGOniBreathComponent> ent)
    {
        if (!HasBreath(ent))
            return false;

        if (_standing.IsDown(ent))
        {
            // It lifts a body that was put down. It does nothing for one that is stunned or too hurt to stand.
            if (HasComp<StunnedComponent>(ent) || HasComp<WolfmedDownedComponent>(ent))
            {
                _popup.PopupEntity(Loc.GetString("wg-oni-breath-cannot-rise"), ent, ent);
                return false;
            }

            _status.TryRemoveStatusEffect(ent, KnockedDown);
            if (_standing.IsDown(ent) && !_standing.Stand(ent))
            {
                _popup.PopupEntity(Loc.GetString("wg-oni-breath-cannot-rise"), ent, ent);
                return false;
            }

            _breath.TryRelease(ent);
            _popup.PopupEntity(Loc.GetString("wg-oni-breath-risen", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        }
        else
        {
            _breath.TryRelease(ent);
            _breath.Steady(ent);
            _popup.PopupEntity(Loc.GetString("wg-oni-breath-steady", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        }

        _audio.PlayPvs(ent.Comp.ReleaseSound, ent);
        return true;
    }

    /// <summary>Claps a breath out: fires near by go out and smoke is gone.</summary>
    public bool TryClap(Entity<WGOniBreathComponent> ent)
    {
        if (!_strength.CanKeep(ent) || !_hands.HasEmptyHands(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-refuse-hands"), ent, ent);
            return false;
        }

        if (!HasBreath(ent) || !_breath.TryRelease(ent))
            return false;

        _audio.PlayPvs(ent.Comp.ClapSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-breath-clap", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        var range = ent.Comp.ClapRange;
        foreach (var burning in _lookup.GetEntitiesInRange<FlammableComponent>(Transform(ent).Coordinates, range))
        {
            if (burning.Comp.OnFire && (burning.Owner == ent.Owner || _interaction.InRangeUnobstructed(ent.Owner, burning.Owner, range)))
                _flammable.Extinguish(burning, burning.Comp);
        }

        foreach (var smoke in _lookup.GetEntitiesInRange<SmokeComponent>(Transform(ent).Coordinates, range))
        {
            // Foam is the same kind of thing, and it may be all that seals a breach. Only smoke blocks the view.
            if (HasComp<OccluderComponent>(smoke) && _interaction.InRangeUnobstructed(ent.Owner, smoke.Owner, range))
                QueueDel(smoke);
        }

        BlowOutTiles(ent, range);
        return true;
    }

    private void BlowOutTiles(EntityUid uid, float range)
    {
        if (Transform(uid).GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var tiles))
            return;

        var here = _transform.GetMapCoordinates(uid);
        foreach (var tile in _map.GetTilesIntersecting(grid, tiles, Box2.CenteredAround(here.Position, new Vector2(range * 2f))))
        {
            if (!_atmosphere.IsHotspotActive(grid, tile.GridIndices))
                continue;

            var spot = new MapCoordinates(_map.GridTileToWorldPos(grid, tiles, tile.GridIndices), here.MapId);
            if (_interaction.InRangeUnobstructed(here, spot, range))
                _atmosphere.HotspotExtinguish(grid, tile.GridIndices);
        }
    }
}
