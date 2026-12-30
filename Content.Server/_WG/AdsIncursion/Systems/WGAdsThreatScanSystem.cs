using System;
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Storage.Components;
using Content.Shared._WG.Xenonids;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Storage.Components;
using Content.Shared.Tag;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.AdsIncursion.Systems;

/// <summary>A registered ADS scan rule and the response used when it matches.</summary>
public sealed record WGAdsThreatScanRule(
    string Id,
    Func<EntityUid, bool> Detect,
    string ResultLine,
    TimeSpan ScanDuration,
    TimeSpan ThreatGrace);

/// <summary>Registers ADS threat checks and finds the first matching rule for a scanned vessel.</summary>
public sealed partial class WGAdsThreatScanSystem : EntitySystem
{
    private const string TajaranSpecies = "Tajaran";
    private const string AdsSide = "ads";
    private static readonly ProtoId<TagPrototype> ChimeraTag = "Chimera";

    public static readonly TimeSpan DefaultScanDuration = TimeSpan.FromSeconds(1);

    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGCrewAlertSystem _alerts = default!;

    private readonly List<WGAdsThreatScanRule> _rules = new();
    private readonly Dictionary<EntityUid, HashSet<EntityUid>> _attackedByAdsGrids = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrewAlertEvent>(OnCrewAlert);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _attackedByAdsGrids.Clear());
        Register(new WGAdsThreatScanRule(
            "Tajaran",
            HasLivingTajaranAboard,
            "wg-ads-zone-hail-tajaran",
            DefaultScanDuration,
            TimeSpan.FromSeconds(5)));
        Register(new WGAdsThreatScanRule(
            "HostileLifeform",
            HasLivingHostileLifeformAboard,
            "wg-ads-zone-hail-hostile-lifeform",
            DefaultScanDuration,
            TimeSpan.FromSeconds(5)));
    }

    /// <summary>Adds a scan rule. Rules are checked in registration order.</summary>
    public void Register(WGAdsThreatScanRule rule)
    {
        if (string.IsNullOrWhiteSpace(rule.Id) || string.IsNullOrWhiteSpace(rule.ResultLine)
            || rule.ScanDuration < TimeSpan.Zero || rule.ThreatGrace < TimeSpan.Zero)
            throw new ArgumentException("ADS scan rules need an id, a result line and non-negative timing.", nameof(rule));

        if (_rules.Any(existing => existing.Id == rule.Id))
            throw new InvalidOperationException($"ADS scan rule '{rule.Id}' is already registered.");

        _rules.Add(rule);
    }

    /// <summary>Returns the first registered rule that detects a threat aboard the vessel.</summary>
    public WGAdsThreatScanRule? Scan(EntityUid vessel)
    {
        foreach (var rule in _rules)
        {
            if (rule.Detect(vessel))
                return rule;
        }

        return null;
    }

    /// <summary>Whether the vessel has attacked any ADS ship this round.</summary>
    public bool IsKnownHostile(EntityUid vessel) => _attackedByAdsGrids.ContainsKey(vessel);

    /// <summary>Whether the vessel has attacked this ADS ship this round.</summary>
    public bool HasAttacked(EntityUid adsGrid, EntityUid vessel)
    {
        return _attackedByAdsGrids.TryGetValue(vessel, out var adsGrids) && adsGrids.Contains(adsGrid);
    }

    private void OnCrewAlert(ref WGCrewAlertEvent args)
    {
        if (!TryComp<WGEncounterGridComponent>(args.Grid, out var marker)
            || !TryComp<WGEncounterComponent>(marker.Encounter, out var encounter)
            || !encounter.Ships.TryGetValue(marker.Key, out var ship)
            || ship.Grid != args.Grid || ship.Side != AdsSide)
            return;

        foreach (var hostile in args.Hostiles)
        {
            if (_alerts.IsAttacker(args.Grid, hostile))
            {
                if (!_attackedByAdsGrids.TryGetValue(hostile, out var adsGrids))
                    _attackedByAdsGrids[hostile] = adsGrids = new HashSet<EntityUid>();

                adsGrids.Add(args.Grid);
            }
        }
    }

    private bool HasLivingTajaranAboard(EntityUid grid)
    {
        var query = EntityQueryEnumerator<HumanoidAppearanceComponent, MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var humanoid, out var mobState, out var xform))
        {
            if (xform.GridUid == grid && humanoid.Species.Id == TajaranSpecies && !InsideClosedStorage(uid)
                && mobState.CurrentState is MobState.Alive or MobState.Critical)
                return true;
        }

        return false;
    }

    private bool HasLivingHostileLifeformAboard(EntityUid grid)
    {
        var xenos = EntityQueryEnumerator<XenoComponent, MobStateComponent, TransformComponent>();
        while (xenos.MoveNext(out var uid, out _, out var mobState, out var xform))
        {
            if (xform.GridUid == grid && !InsideClosedStorage(uid)
                && mobState.CurrentState is MobState.Alive or MobState.Critical)
                return true;
        }

        var tagged = EntityQueryEnumerator<TagComponent, MobStateComponent, TransformComponent>();
        while (tagged.MoveNext(out var uid, out var tags, out var mobState, out var xform))
        {
            if (xform.GridUid == grid && _tags.HasTag(tags, ChimeraTag) && !InsideClosedStorage(uid)
                && mobState.CurrentState is MobState.Alive or MobState.Critical)
                return true;
        }

        return false;
    }

    private bool InsideClosedStorage(EntityUid uid)
    {
        return TryComp<InsideEntityStorageComponent>(uid, out var inside)
            && TryComp<EntityStorageComponent>(inside.Storage, out var storage)
            && !storage.Open;
    }
}
