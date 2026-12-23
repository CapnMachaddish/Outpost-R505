using Content.Server._WG.Caverns;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Shared.DoAfter;
using Robust.Shared.Timing;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._CE.ZLevels.Core.EntitySystems;
using Content.Shared._WG.Liquids;
using Content.Shared.ActionBlocker;
using Content.Shared.Atmos;
using Content.Shared.Buckle.Components;
using Content.Shared.Maps;
using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Liquids;

public sealed partial class WGOceanSystem
{
    [Dependency] private WGLiquidSystem _water = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private CESharedZLevelsSystem _levels = default!;
    [Dependency] private WGCavernStairsSystem _rescue = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TurfSystem _turf = default!;

    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _strokes = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IGameTiming _diveTime = default!;
    private readonly Dictionary<EntityUid, TimeSpan> _gasping = new();
    private static readonly SoundSpecifier Descent = new SoundPathSpecifier("/Audio/_WG/Liquids/dive.ogg");
    private static readonly SoundSpecifier Breach = new SoundPathSpecifier("/Audio/_WG/Liquids/surface.ogg");
    private static readonly SoundSpecifier Drowning = new SoundPathSpecifier("/Audio/Effects/Chemistry/bubbles.ogg");

    private void InitializeDiving()
    {
        InitializeSwimAction();
        SubscribeLocalEvent<InputMoverComponent, WGSwimStrokeEvent>(OnCross);
        SubscribeLocalEvent<RespiratorComponent, ComponentShutdown>((Entity<RespiratorComponent> ent, ref ComponentShutdown ev) =>
            _gasping.Remove(ent.Owner));
        SubscribeLocalEvent<RespiratorComponent, DamageChangedEvent>(OnDrowning);
        SubscribeLocalEvent<InputMoverComponent, GetVerbsEvent<Verb>>(OnDiveVerb);
        SubscribeLocalEvent<RespiratorComponent, InhaleLocationEvent>(OnBreathe, after: new[] { typeof(InternalsSystem) });
    }

    private bool HeadUnder(EntityUid uid) => _water.HeadUnder(uid, _water.Contact(uid));

    /// <summary>Check the departure tile for both controls and the stroke itself. Zero depth means rock overhead.</summary>
    private bool TrySwimDepth(EntityUid uid, bool ascending, out float depth)
    {
        depth = 0f;
        if (_water.Incorporeal(uid))
            return false;

        if (ascending)
        {
            var xf = Transform(uid);
            if (!_water.OpenSea(xf))
                return false;
            if (_turf.TryGetTileRef(xf.Coordinates, out var bed))
                depth = _turf.GetContentTileDefinition(bed.Value).WGBedDepth;
            return true;
        }

        if (_water.Contact(uid, out var tile) is not { Infinite: true, Depth: >= WGSwimming.MinimumDepth })
            return false;
        var def = _turf.GetContentTileDefinition(tile);
        depth = def.WGLiquidDepth;
        return def.WGSeabedTile != null;
    }

    /// <summary>Only actual oxygen loss makes noise. Breathing checks and functioning internals stay quiet.</summary>
    private void OnDrowning(Entity<RespiratorComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageDelta != null && args.DamageDelta.DamageDict.TryGetValue("Asphyxiation", out var loss) &&
            loss > 0 && HeadUnder(ent) && _gasping.GetValueOrDefault(ent) <= _diveTime.CurTime)
        {
            _gasping[ent] = _diveTime.CurTime + TimeSpan.FromSeconds(3);
            _audio.PlayPvs(Drowning, ent, AudioParams.Default.WithVolume(-3f).WithPitchScale(0.72f));
        }
    }

    /// <summary>Internals supply gas before open water does.</summary>
    private void OnBreathe(Entity<RespiratorComponent> ent, ref InhaleLocationEvent args)
    {
        if (!HeadUnder(ent))
        {
            if (_gasping.Remove(ent) && _mobs.IsAlive(ent))
                _chat.TryEmoteWithChat(ent, "Gasp", ChatTransmitRange.HideChat, ignoreActionBlocker: true);
            return;
        }
        if (args.Gas != null)
            return;
        var submerged = HasComp<WGSwimBelowComponent>(Transform(ent).GridUid);

        // Use the ordinary lung metabolism. Water breathers metabolise vapour, air breathers run out of oxygen.
        var water = new GasMixture(Atmospherics.BreathVolume) { Temperature = submerged ? 285.15f : 298.15f };
        water.SetMoles(Gas.WaterVapor, 0.021f);
        args.Gas = water;
    }

    private void OnDiveVerb(Entity<InputMoverComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User != ent.Owner || !args.CanInteract || !args.CanAccess ||
            !TryComp<WGOceanLayerComponent>(Transform(ent).ParentUid, out var layer))
            return;

        var uid = ent.Owner;
        var ascending = layer.Submerged;
        AddGatherVerb(uid, args);
        if (!TrySwimDepth(uid, ascending, out _))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(ascending ? "wg-liquids-surface-verb" : "wg-liquids-dive"),
            Act = () =>
            {
                if (!BeginCross(uid, ascending))
                    _popup.PopupEntity(Loc.GetString("wg-liquids-blocked"), uid, uid);
            },
        });
    }

    /// <summary>
    /// Let the swimmer drift while stroking. Recheck both ends at completion. False if the way is blocked. A refusal by
    /// something else counts as true, as it has given its own reason.
    /// </summary>
    private bool BeginCross(EntityUid uid, bool ascending)
    {
        if (Transform(uid).GridUid is not { } from || !TrySwimDepth(uid, ascending, out var depth) || depth <= 0f)
            return false;
        if (CrossRefused(uid, ascending))
            return true;
        var duration = TimeSpan.FromSeconds((0.45f + Math.Min(depth, 8f) * 0.15f) / _water.SwimmingModifiers(uid).Speed);
        var ev = new WGSwimStrokeEvent { Ascending = ascending, From = GetNetEntity(from) };
        if (!_strokes.TryStartDoAfter(new DoAfterArgs(EntityManager, uid, duration, ev, uid)
            { BreakOnMove = false, NeedHand = false }))
            return false;
        _audio.PlayPvs(Descent, uid, AudioParams.Default.WithVolume(-8f));
        return true;
    }

    private bool CrossRefused(EntityUid uid, bool ascending)
    {
        var attempt = new WGSwimCrossAttemptEvent(ascending);
        RaiseLocalEvent(uid, ref attempt);
        return attempt.Cancelled;
    }

    private void OnCross(Entity<InputMoverComponent> ent, ref WGSwimStrokeEvent args)
    {
        if (args.Handled || args.Cancelled || GetEntity(args.From) != Transform(ent).GridUid)
            return;
        args.Handled = true;
        if (!TryCross(ent, args.Ascending))
        {
            _popup.PopupEntity(Loc.GetString("wg-liquids-blocked"), ent.Owner, ent.Owner);
            return;
        }
        _audio.PlayPvs(args.Ascending ? Breach : Descent, ent, AudioParams.Default.WithVolume(-5f));
        if (HasComp<Robust.Shared.Player.ActorComponent>(ent))
            RefreshSwimAction(ent);
    }

    /// <summary>Stream in the destination and refuse to cross into another grid's interior.</summary>
    private bool CanLand(TransformComponent xform, EntityUid to, bool ascending, bool singleTile = false)
    {
        if (!TryComp<BiomeComponent>(to, out var biome) || !TryComp<MapGridComponent>(to, out var target))
            return false;

        var position = _transform.GetWorldPosition(xform);
        var index = _map.WorldToTile(to, target, position);
        if (singleTile)
            _biome.WgLoadSeabedTile((to, biome, target), index);
        else
            _biome.WgLoadStairsLanding((to, biome, target), index);

        if (!_map.TryGetTileRef(to, target, index, out var tile) || tile.Tile.IsEmpty)
            return false;
        var def = _turf.GetContentTileDefinition(tile);
        if (ascending ? def.WGSeabedTile == null : !CanOccupyBed(def) || !_water.OpenSea(to, index))
            return false;

        return _map.TryFindGridAt(Transform(to).MapID, position, out var landing, out _) && landing == to &&
               !_turf.IsTileBlocked(tile, CollisionGroup.MobMask);
    }

    /// <summary>Custom underwater floors have no natural depth. Only island rock and wading beds exclude divers.</summary>
    private static bool CanOccupyBed(ContentTileDefinition def) =>
        def.ID != "WGIslandBase" && def.WGBedDepth is not (> 0f and < WGSwimming.MinimumDepth);

    /// <summary>Clear vertical motion on arrival, including for cargo without a player controller.</summary>
    private bool CrossLayer(EntityUid uid, WGOceanLayerComponent layer)
    {
        if (!_levels.TryMove(uid, layer.Submerged ? 1 : -1) || Transform(uid).MapUid != layer.Other)
            return false;
        if (HasComp<CEZPhysicsComponent>(uid))
        {
            _levels.SetZPosition(uid, 0);
            _levels.SetZVelocity(uid, 0);
        }
        return true;
    }

    /// <summary>Load the far side before moving. A swimmer can surface only in open water.</summary>
    public bool TryCross(EntityUid uid, bool ascending)
    {
        if (TerminatingOrDeleted(uid) || !_blocker.CanInteract(uid, uid) ||
            !HasComp<InputMoverComponent>(uid) || HasComp<MapGridComponent>(uid) ||
            TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled)
            return false;

        var xform = Transform(uid);
        if (xform.GridUid is not { } from || xform.ParentUid != from ||
            !TryComp<WGOceanLayerComponent>(from, out var layer) || layer.Submerged != ascending ||
            !TrySwimDepth(uid, ascending, out _) ||
            !CanLand(xform, layer.Other, ascending) || CrossRefused(uid, ascending))
            return false;

        return CrossWithTow(uid, from, layer, standing: false);
    }

    /// <summary>Check both ends of a tow before a level change releases the pull joint.</summary>
    private bool CrossWithTow(EntityUid uid, EntityUid from, WGOceanLayerComponent layer, bool standing)
    {
        var pulled = CompOrNull<PullerComponent>(uid)?.Pulling;
        if (pulled is { } passenger && !TerminatingOrDeleted(passenger) &&
            (!layer.Submerged && !TrySwimDepth(passenger, false, out _) ||
             !CanLand(Transform(passenger), layer.Other, layer.Submerged, singleTile: standing)))
            return false;

        if (!CrossLayer(uid, layer))
            return false;

        if (pulled is { } other && !TerminatingOrDeleted(other) && !HasComp<MapGridComponent>(other) &&
            !Transform(other).Anchored && Transform(other).MapUid == from &&
            CrossLayer(other, layer))
        {
            // Stand the load beside its rescuer before the next support check can sink it again.
            if (standing)
                _transform.SetCoordinates(other, Transform(uid).Coordinates);
            _rescue.BringPulledSoon(uid, other);
        }

        return true;
    }
}
