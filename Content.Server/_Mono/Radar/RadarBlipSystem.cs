using System.Numerics;
using Content.Server._Mono.Projectiles.TargetGuided;
using Content.Server._Mono.Projectiles.TargetSeeking;
using Content.Shared._Mono.Radar;
using Content.Shared.Projectiles;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server._Mono.Radar;

public sealed partial class RadarBlipSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    // Pooled collections to avoid per-request heap churn
    private readonly List<BlipNetData> _tempBlipsCache = new();
    private readonly List<MissileVectorNetData> _tempMissileCache = new();
    private readonly List<HitscanNetData> _tempHitscansCache = new();
    private readonly List<EntityUid> _tempSourcesCache = new();
    private readonly List<BlipConfig> _tempPaletteCache = new();
    private readonly Dictionary<BlipConfig, ushort> _paletteIndex = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RequestBlipsEvent>(OnBlipsRequested);
        SubscribeLocalEvent<RadarBlipComponent, ComponentShutdown>(OnBlipShutdown);
        SubscribeLocalEvent<RadarBlipComponent, ComponentStartup>(WGOnBlipStartup); // WOLFGATE(Performance): new blips join the cached squares before the next sort
        SubscribeLocalEvent<RadarBlipComponent, AnchorStateChangedEvent>(WGOnBlipAnchored); // WOLFGATE(Performance): a blip bolted down or come loose is filed anew at once
    }

    private void OnBlipsRequested(RequestBlipsEvent ev, EntitySessionEventArgs args)
    {
        if (!TryGetEntity(ev.Radar, out var radarUid)
            || !TryComp<RadarConsoleComponent>(radarUid, out var radar)
        )
            return;

        WGNoteRequest(args.SenderSession); // WOLFGATE(Performance): removals go only to sessions that asked recently
        // WOLFGATE(Performance) START: the server caps how often it answers one player; the client's throttle is not enforced
        if (!WGTakeRequest(args.SenderSession))
            return;
        // WOLFGATE END

        var sourcesEv = new GetRadarSourcesEvent();
        RaiseLocalEvent(radarUid.Value, ref sourcesEv);

        // Reuse pooled sources list
        _tempSourcesCache.Clear();
        if (sourcesEv.Sources != null)
            _tempSourcesCache.AddRange(sourcesEv.Sources);
        else
            _tempSourcesCache.Add(radarUid.Value);

        // WOLFGATE(Performance): what is bolted to a ship is looked at twice a second, not for every answer
        var wgBolted = WGBoltedDue(args.SenderSession, radarUid.Value, ev.WGFresh);
        AssembleBlipsReport((EntityUid)radarUid, _tempSourcesCache, radar, wgBolted); // WOLFGATE(Performance)
        AssembleHitscanReport((EntityUid)radarUid, _tempSourcesCache, radar);

        // Combine the blips and hitscan lines
        var giveEv = new GiveBlipsEvent(_tempPaletteCache, _tempBlipsCache, _tempMissileCache, _tempHitscansCache);
        // WOLFGATE(Performance) START: only the bolted blips this player doesn't hold yet
        if (wgBolted)
            WGAddBolted(giveEv, args.SenderSession, ev.WGFresh);
        // WOLFGATE END
        RaiseNetworkEvent(giveEv, args.SenderSession);

        _tempBlipsCache.Clear();
        _tempMissileCache.Clear();
        _tempHitscansCache.Clear();
        _tempSourcesCache.Clear();
        _tempPaletteCache.Clear();
        _paletteIndex.Clear();
    }

    private void OnBlipShutdown(EntityUid blipUid, RadarBlipComponent component, ref ComponentShutdown args) // WOLFGATE(EngineCompat): engine v297 raises ComponentShutdown by-ref
    {
        var netBlipUid = GetNetEntity(blipUid);
        // WOLFGATE(Performance) START: send removals only to recent radar users, none during round cleanup
        // var removalEv = new BlipRemovalEvent(netBlipUid);
        // RaiseNetworkEvent(removalEv);
        WGSendRemoval(netBlipUid);
        // WOLFGATE END
    }

    private void AssembleBlipsReport(EntityUid uid, List<EntityUid> sources, RadarConsoleComponent? component = null, bool wgBolted = true) // WOLFGATE(Performance): whether to look at bolted blips
    {
        if (!Resolve(uid, ref component))
            return;

        var radarXform = Transform(uid);
        var radarGrid = radarXform.GridUid;
        var radarMapId = radarXform.MapID;
        WGBeginReport(); // WOLFGATE(Performance): missile arcs go only with blips this radar is sent

        // WOLFGATE(Performance) START: radars share one walk of the blips per tick and skip the squares out of reach
        // var blipQuery = EntityQueryEnumerator<RadarBlipComponent, TransformComponent, PhysicsComponent>();
        foreach (var wgBlip in WGBlipsInReach(radarMapId, sources, wgBolted))
        {
            var (_, blip, blipXform, _, _) = wgBlip;
            if (blip.Deleted)
                continue;
        // WOLFGATE END

            var blipGrid = blipXform.GridUid;

            if (blip.RequireNoGrid && blipGrid != null // if we want no grid but we are on a grid
                || !blip.VisibleFromOtherGrids && blipGrid != radarGrid // or if we don't want to be visible from other grids but we're on another grid
            )
                continue; // don't show this blip

            // WOLFGATE(Performance) START: what is sent of a blip doesn't depend on who asks, so it is worked out once a tick
            WGAddBlip(wgBlip, wgBolted);
            /*
            var netBlipUid = GetNetEntity(blipUid);

            var blipVelocity = _physics.GetMapLinearVelocity(blipUid, blipPhysics, blipXform);

            // due to PVS being a thing, things will break if we try to parent to not the map or a grid
            var coord = blipXform.Coordinates;
            if (blipXform.ParentUid != blipXform.MapUid && blipXform.ParentUid != blipGrid)
                coord = _xform.WithEntityId(coord, blipGrid ?? blipXform.MapUid!.Value);

            var gridCfg = (BlipConfig?)null;
            var rotation = _xform.GetWorldRotation(blipXform);

            // we're parented to either the map or a grid and this is relative velocity so account for grid movement
            if (blipGrid != null)
            {
                var gridXform = Transform(blipGrid.Value);
                if (TryComp<PhysicsComponent>(blipGrid.Value, out var gridBody)) // prevent log spam
                    blipVelocity -= _physics.GetLinearVelocity(blipGrid.Value, coord.Position, gridBody);
                // it's local-frame velocity so rotate it too
                blipVelocity = (-gridXform.LocalRotation).RotateVec(blipVelocity);
                // and also offset the rotation
                rotation -= gridXform.LocalRotation;
                // and hijack our shape if we want to
                gridCfg = blip.GridConfig;
            }

            var configIdx = GetOrAddConfig(blip.Config);
            ushort? gridConfigIdx = gridCfg is { } gridCf ? GetOrAddConfig(gridCf) : null;

            // ideally we would handle blips being culled by detection on server but detection grid culling is already clientside so might as well
            _tempBlipsCache.Add(new(netBlipUid,
                            GetNetCoordinates(coord),
                            blipVelocity,
                            rotation,
                            configIdx,
                            gridConfigIdx));
            */
            // WOLFGATE END
        }

        var missileQuery = EntityQueryEnumerator<TargetSeekingComponent, RadarBlipComponent, TransformComponent>();
        while (missileQuery.MoveNext(out var missile, out var seeker, out var missileBlip, out var missileBlipXform))
        {
            if (!_wgReported.Contains(missile)) // WOLFGATE(Performance): missile arcs go only with blips this radar is sent
                continue; // WOLFGATE(Performance)

            var netMissileUid = GetNetEntity(missile);
            var missileArc = MathHelper.DegreesToRadians(seeker.ScanArc);
            if (seeker.ArcLines)
                _tempMissileCache.Add(new(netMissileUid,
                    (float)(seeker.MaxSpeed * 0.2),
                    missileArc));
        }
        // Check for SACLOS/mouse-guided missiles to add their directional lines to the console.
        var saclosQuery = EntityQueryEnumerator<TargetGuidedComponent, RadarBlipComponent, TransformComponent>();
        while (saclosQuery.MoveNext(out var missile, out var seeker, out var missileBlip, out var missileBlipXform))
        {
            if (!_wgReported.Contains(missile)) // WOLFGATE(Performance): missile arcs go only with blips this radar is sent
                continue; // WOLFGATE(Performance)

            var netMissileUid = GetNetEntity(missile);
            if (seeker.RadarLines)
                _tempMissileCache.Add(new(netMissileUid,
                    (float)(seeker.CurrentSpeed * 0.2),
                    0));
        }
    }

    /// <summary>
    /// Gets or create palette index for blip config.
    /// </summary>
    private ushort GetOrAddConfig(BlipConfig config)
    {
        if (_paletteIndex.TryGetValue(config, out var index))
            return index;

        if (_tempPaletteCache.Count >= ushort.MaxValue)
        {
            Log.Error($"Blip config count overflow! Reached max {ushort.MaxValue}, but trying to add more.");
            return 0;
        }

        index = (ushort)_tempPaletteCache.Count;
        _tempPaletteCache.Add(config);
        _paletteIndex[config] = index;
        return index;
    }

    /// <summary>
    /// Assembles trajectory information for hitscan projectiles to be displayed on radar
    /// </summary>
    private void AssembleHitscanReport(EntityUid uid, List<EntityUid> sources, RadarConsoleComponent? component = null)
    {
        if (!Resolve(uid, ref component))
            return;

        var radarXform = Transform(uid);

        var hitscanQuery = EntityQueryEnumerator<HitscanRadarComponent>();
        WGNoteSources(sources); // WOLFGATE(Performance): source positions are taken once, not twice per hitscan

        while (hitscanQuery.MoveNext(out var hitscanUid, out var hitscan))
        {
            if (!hitscan.Enabled)
                continue;

            // WOLFGATE(Performance) START: source positions are taken once, and only lines passing within range are sent
            // The upstream test skipped only lines ending in range and sent every far one.
            // if (!NearAnySources(hitscan.StartPosition, sources, component.MaxRange) && NearAnySources(hitscan.EndPosition, sources, component.MaxRange))
            if (!WGLineInReach(hitscan.StartPosition, hitscan.EndPosition, _wgSourcePositions, component.MaxRange))
                continue;
            // WOLFGATE END

            _tempHitscansCache.Add(new(hitscan.StartPosition, hitscan.EndPosition, hitscan.LineThickness, hitscan.RadarColor));
        }
    }

    private bool NearAnySources(Vector2 coord, List<EntityUid> sources, float range)
    {
        var rsqr = range * range;
        foreach (var source in sources)
        {
            var pos = _xform.GetWorldPosition(source);
            if ((pos - coord).LengthSquared() < rsqr)
                return true;
        }
        return false;
    }
}
