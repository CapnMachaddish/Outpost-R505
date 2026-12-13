using Content.Server._WG.Wolfmed.Gore;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Performance;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Damage;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Wolfmed.Damage;

/// <summary>
/// VISUALS: the open wound and the rot on each organic limb, for the humanoid sprite, and the blood colour the wound
/// is tinted with. Rides <see cref="PartDamageVisualsComponent"/> beside the degradation stage and the treatment.
/// </summary>
/// <remarks>
/// A new wound or a bleed change refreshes its body on the next tick. What raises nothing (an infection reaching
/// Septic, a wound closing, a drug stopping a bleed) is caught by a sweep every wolfmed.overlay_refresh_seconds.
/// Machines keep their chassis visuals: a mechanical part never shows either overlay.
/// </remarks>
public sealed partial class WolfmedWoundOverlaySystem : EntitySystem
{
    /// <summary>What a wound is tinted when its body has no blood reagent to read.</summary>
    public static readonly Color FallbackBlood = Color.FromHex("#800000");

    /// <summary>Bodies a tick takes from the sweep, fixed when the sweep starts so it finishes within its interval.</summary>
    private int _sweepShare = 1;

    [Dependency] private IConfigurationManager _cfg = default!;

    [Dependency] private Content.Server._WG.Dormancy.WGDormancySystem _dormancy = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private WolfmedGoreSystem _gore = default!;
    [Dependency] private WolfmedWoundTraitSystem _traits = default!;
    [Dependency] private WoundDamageProjectionSystem _projection = default!;

    private EntityQuery<BodyComponent> _bodyQuery;
    private EntityQuery<BodyPartComponent> _partQuery;
    private EntityQuery<ContainerManagerComponent> _containerQuery;
    private EntityQuery<WoundableComponent> _woundableQuery;
    private EntityQuery<WoundComponent> _woundQuery;
    private EntityQuery<WoundBleedingComponent> _bleedingQuery;
    private EntityQuery<WolfmedStumpComponent> _stumpQuery;
    private EntityQuery<WolfmedNecrosisComponent> _necrosisQuery;
    private EntityQuery<WolfmedInfectionComponent> _infectionQuery;

    private float _streamRate;
    private float _refreshSeconds;

    private readonly HashSet<EntityUid> _pending = new();
    private readonly List<EntityUid> _refreshing = new();

    /// <summary>Bodies whose wounds just changed, refreshed on the next tick ahead of the sweep.</summary>
    private readonly HashSet<EntityUid> _changed = new();

    private TimeSpan _nextSweep;
    private readonly Dictionary<HumanoidVisualLayers, WolfmedWoundOverlay> _woundScratch = new();
    private readonly HashSet<HumanoidVisualLayers> _rotScratch = new();
    private readonly Dictionary<WolfmedArterySite, WolfmedArteryOverlay> _arteryScratch = new();
    private readonly Dictionary<WolfmedArterySite, WolfmedWoundOverlay> _stumpScratch = new();
    private readonly HashSet<(BodyPartType, BodyPartSymmetry)> _presentScratch = new();
    private readonly List<Entity<BodyPartComponent>> _partScratch = new();
    private readonly List<Entity<WoundComponent>> _partWoundScratch = new();

    /// <summary>Part slot to its container ID, so the body walk builds no strings.</summary>
    private readonly Dictionary<string, string> _slotContainerIds = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _bodyQuery = GetEntityQuery<BodyComponent>();
        _partQuery = GetEntityQuery<BodyPartComponent>();
        _containerQuery = GetEntityQuery<ContainerManagerComponent>();
        _woundableQuery = GetEntityQuery<WoundableComponent>();
        _woundQuery = GetEntityQuery<WoundComponent>();
        _bleedingQuery = GetEntityQuery<WoundBleedingComponent>();
        _stumpQuery = GetEntityQuery<WolfmedStumpComponent>();
        _necrosisQuery = GetEntityQuery<WolfmedNecrosisComponent>();
        _infectionQuery = GetEntityQuery<WolfmedInfectionComponent>();
        Subs.CVar(_cfg, WolfmedCVars.WoundOverlayStreamRate, value => _streamRate = value, true);
        Subs.CVar(_cfg, WolfmedCVars.OverlayRefreshSeconds, value => _refreshSeconds = value, true);

        SubscribeLocalEvent<WolfmedWoundLifecycleEvent>(OnWoundLifecycle);
        // Free pair: the treatment overlay holds this event on WoundComponent, Onyx raises it and subscribes nothing.
        SubscribeLocalEvent<WoundBleedingComponent, WoundBleedingChangedEvent>(OnBleedingChanged);
        SubscribeLocalEvent<WolfmedBleedSpurtEvent>(OnBleedSpurt);
    }

    /// <summary>
    /// A blood spurt stamps the spray time when an artery on the sprite is spurting, so the client plays the spray. The
    /// looks are recomputed first: a part put back on or a bleed that ran out only reaches the sweep, and the stamp must
    /// go out with the looks it was decided on.
    /// </summary>
    private void OnBleedSpurt(ref WolfmedBleedSpurtEvent args)
    {
        Refresh(args.Body);
        if (!TryComp(args.Body, out PartDamageVisualsComponent? visual))
            return;

        foreach (var look in visual.Arteries.Values)
        {
            if (look != WolfmedArteryOverlay.Bleeding)
                continue;

            visual.ArterySprayAt = _timing.CurTime;
            Dirty(args.Body, visual);
            return;
        }
    }

    private void OnWoundLifecycle(ref WolfmedWoundLifecycleEvent args) => Queue(args.Part);

    private void OnBleedingChanged(Entity<WoundBleedingComponent> wound, ref WoundBleedingChangedEvent args) =>
        Queue(args.Part);

    private void Queue(EntityUid part)
    {
        if (!TerminatingOrDeleted(part) && CompOrNull<BodyPartComponent>(part)?.Body is { } body)
            _changed.Add(body);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var sweeping = now >= _nextSweep;
        if (sweeping)
        {
            _nextSweep = now + TimeSpan.FromSeconds(MathF.Max(0.1f, _refreshSeconds));
            var hosts = EntityQueryEnumerator<WoundHostComponent, PartDamageVisualsComponent>();
            while (hosts.MoveNext(out var uid, out _, out _))
            {
                if (!_dormancy.BodySleeps(uid))
                    _pending.Add(uid);
            }

            // Each tick takes its share of the sweep, so a full server doesn't refresh every body on one.
            _sweepShare = _pending.Count / WGTickSpread.Period(_timing, MathF.Max(0.1f, _refreshSeconds)) + 1;
        }

        if (_pending.Count == 0 && _changed.Count == 0)
            return;

        // A body both changed and due in the sweep is refreshed once, as a changed one.
        _refreshing.Clear();
        var taken = 0;
        foreach (var body in _pending)
        {
            if (taken >= _sweepShare)
                break;
            if (_changed.Contains(body))
                continue;
            taken++;
            _refreshing.Add(body);
        }
        _refreshing.AddRange(_changed);
        _changed.Clear();

        foreach (var body in _refreshing)
        {
            _pending.Remove(body);
            Refresh(body);
        }
    }

    /// <summary>Recomputes a body's wound and rot overlays and networks them when they changed. Public for tests.</summary>
    public void Refresh(EntityUid body)
    {
        if (TerminatingOrDeleted(body) || !TryComp(body, out WoundHostComponent? host) ||
            !TryComp(body, out PartDamageVisualsComponent? visual))
            return;

        var streamRate = _streamRate;
        var wounds = _woundScratch;
        var rot = _rotScratch;
        var arteries = _arteryScratch;
        var stumps = _stumpScratch;
        var present = _presentScratch;
        var parts = _partScratch;
        var partWounds = _partWoundScratch;
        wounds.Clear();
        rot.Clear();
        arteries.Clear();
        stumps.Clear();
        present.Clear();
        GetParts(body, parts);
        for (var i = 0; i < parts.Count; i++)
        {
            present.Add((parts[i].Comp.PartType, parts[i].Comp.Symmetry));
        }

        for (var i = 0; i < parts.Count; i++)
        {
            var (part, bodyPart) = parts[i];
            // One read of the part's wound container serves every pass below; most parts have nothing to show.
            GetWounds(part, partWounds);
            if (partWounds.Count == 0 && !IsRotting(part, partWounds))
                continue;

            if (!_projection.TryGetVisualLayer(part, out var layer) || !_woundableQuery.TryComp(part, out var woundable) ||
                !_traits.IsOrganic((part, woundable)))
                continue;

            var look = GetWoundOverlay(partWounds, host.DismembermentWound, streamRate);
            if (look != WolfmedWoundOverlay.None &&
                (!wounds.TryGetValue(layer, out var current) || WolfmedWoundOverlays.Rank(look) > WolfmedWoundOverlays.Rank(current)))
                wounds[layer] = look;

            if (IsRotting(part, partWounds))
                rot.Add(layer);

            CollectSites(bodyPart, partWounds, host.DismembermentWound, streamRate, present, arteries, stumps);
        }

        parts.Clear();
        partWounds.Clear();

        var colour = _gore.GetBloodColor(body) ?? FallbackBlood;
        if (Same(visual.Wounds, wounds) && visual.Rot.SetEquals(rot) && visual.WoundColor == colour &&
            Same(visual.Arteries, arteries) && Same(visual.Stumps, stumps))
            return;

        visual.Wounds = new Dictionary<HumanoidVisualLayers, WolfmedWoundOverlay>(wounds);
        visual.Rot = new HashSet<HumanoidVisualLayers>(rot);
        visual.WoundColor = colour;
        visual.Arteries = new Dictionary<WolfmedArterySite, WolfmedArteryOverlay>(arteries);
        visual.Stumps = new Dictionary<WolfmedArterySite, WolfmedWoundOverlay>(stumps);
        Dirty(body, visual);
    }

    /// <summary>
    /// Playtest 4: the arteries and stumps this part puts on the sprite. A cut artery on the part itself is the part's
    /// own site; a stump wound on it is the site of the part that was torn off, unless that part is back on, and that
    /// site also gets the stump: the art whenever the stump is open, a drip or trickle by the part's stream rate while
    /// it bleeds. The artery look follows the blood spurts' rule (<c>WolfmedBleedSpurtSystem.HasSpurtSource</c>): a
    /// stump spurts while it bleeds untreated, a cut artery while it bleeds at all; anything else open is the still
    /// artery. The worse look wins a shared site.
    /// </summary>
    public void CollectSites(Entity<BodyPartComponent, WoundableComponent> part, ProtoId<WoundPrototype> stump,
        float streamRate, HashSet<(BodyPartType, BodyPartSymmetry)> present,
        Dictionary<WolfmedArterySite, WolfmedArteryOverlay> arteries, Dictionary<WolfmedArterySite, WolfmedWoundOverlay> stumps)
    {
        GetWounds(part.Owner, _partWoundScratch);
        CollectSites(part.Comp1, _partWoundScratch, stump, streamRate, present, arteries, stumps);
        _partWoundScratch.Clear();
    }

    private void CollectSites(BodyPartComponent part, List<Entity<WoundComponent>> partWounds, ProtoId<WoundPrototype> stump,
        float streamRate, HashSet<(BodyPartType, BodyPartSymmetry)> present,
        Dictionary<WolfmedArterySite, WolfmedArteryOverlay> arteries, Dictionary<WolfmedArterySite, WolfmedWoundOverlay> stumps)
    {
        for (var i = 0; i < partWounds.Count; i++)
        {
            var wound = partWounds[i];
            if (wound.Comp.State != WoundState.Open)
                continue;

            WolfmedArterySite? site;
            var rate = _bleedingQuery.TryComp(wound, out var bleeding) ? bleeding.CurrentRate : 0f;
            var spurting = rate > 0f;
            if (wound.Comp.Prototype == stump)
            {
                if (!_stumpQuery.TryComp(wound, out var tag) || present.Contains((tag.PartType, tag.Symmetry)))
                    continue;

                site = WolfmedArterySites.ForPart(tag.PartType, tag.Symmetry, true);
                // A stump whose bleed has run out has no bleeding component at all; && so it is never read then.
                spurting = spurting && bleeding!.Treatment == BleedingTreatment.None;
                if (site is { } where)
                {
                    var stumpLook = rate <= 0f ? WolfmedWoundOverlay.Old
                        : rate >= streamRate ? WolfmedWoundOverlay.Stream : WolfmedWoundOverlay.Drip;
                    if (!stumps.TryGetValue(where, out var currentStump) ||
                        WolfmedWoundOverlays.Rank(stumpLook) > WolfmedWoundOverlays.Rank(currentStump))
                        stumps[where] = stumpLook;
                }
            }
            else if (_traits.TryGetBehavior(new Entity<WoundComponent?>(wound.Owner, wound.Comp), out WolfmedArterialBleedBehavior _))
            {
                site = WolfmedArterySites.ForPart(part.PartType, part.Symmetry, false);
            }
            else
            {
                continue;
            }

            if (site is not { } at)
                continue;

            var look = spurting ? WolfmedArteryOverlay.Bleeding : WolfmedArteryOverlay.Still;
            if (!arteries.TryGetValue(at, out var current) || look > current)
                arteries[at] = look;
        }
    }

    /// <summary>
    /// A drip while any open wound on the part bleeds, a trickle once the part bleeds at the stream rate, and the still
    /// wound once every bleed on it has clotted or been dressed. Stump wounds are left out: the stump draws itself.
    /// </summary>
    public WolfmedWoundOverlay GetWoundOverlay(Entity<WoundableComponent> part, ProtoId<WoundPrototype> stump,
        float streamRate)
    {
        GetWounds(part.Owner, _partWoundScratch);
        var look = GetWoundOverlay(_partWoundScratch, stump, streamRate);
        _partWoundScratch.Clear();
        return look;
    }

    private WolfmedWoundOverlay GetWoundOverlay(List<Entity<WoundComponent>> partWounds, ProtoId<WoundPrototype> stump,
        float streamRate)
    {
        var rate = 0f;
        var open = false;
        for (var i = 0; i < partWounds.Count; i++)
        {
            var wound = partWounds[i];
            if (wound.Comp.State != WoundState.Open)
                continue;

            // Playtest 4: a stump draws at the joint it was torn from (the Stumps table), not as a glyph on the part.
            if (wound.Comp.Prototype == stump)
                continue;

            // The bleeding component comes with a bleed that rolled and goes when the wound drops under its bleeding
            // stage; a dressing or clotting leaves it at zero, which is the still wound.
            if (_bleedingQuery.TryComp(wound, out var bleeding))
            {
                open = true;
                rate += bleeding.CurrentRate;
            }
        }

        if (rate > 0f)
            return rate >= streamRate ? WolfmedWoundOverlay.Stream : WolfmedWoundOverlay.Drip;

        return open ? WolfmedWoundOverlay.Old : WolfmedWoundOverlay.None;
    }

    /// <summary>Dead tissue, or an infection on the part at its top stage.</summary>
    public bool IsRotting(Entity<WoundableComponent> part)
    {
        GetWounds(part.Owner, _partWoundScratch);
        var rotting = IsRotting(part.Owner, _partWoundScratch);
        _partWoundScratch.Clear();
        return rotting;
    }

    private bool IsRotting(EntityUid part, List<Entity<WoundComponent>> partWounds)
    {
        if (_necrosisQuery.TryComp(part, out var necrosis) && necrosis.Necrotic)
            return true;

        for (var i = 0; i < partWounds.Count; i++)
        {
            if (_infectionQuery.TryComp(partWounds[i], out var infection) && infection.Stage == WolfmedInfectionStage.Septic)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Every part attached to the body, root first, the same set <c>SharedBodySystem.GetBodyChildren</c> yields,
    /// without its nested iterators or the container ID it builds per slot. Public for tests.
    /// </summary>
    public void GetParts(EntityUid body, List<Entity<BodyPartComponent>> into)
    {
        into.Clear();
        if (!_bodyQuery.TryComp(body, out var bodyComp) || bodyComp.RootContainer is not { } root ||
            root.ContainedEntity is not { } rootUid || !_partQuery.TryComp(rootUid, out var rootPart))
            return;

        // Breadth-first over the list itself: each part's attached children are appended behind it.
        into.Add((rootUid, rootPart));
        for (var i = 0; i < into.Count; i++)
        {
            var (uid, part) = into[i];
            if (part.Children.Count == 0 || !_containerQuery.TryComp(uid, out var manager))
                continue;

            foreach (var slotId in part.Children.Keys)
            {
                if (!_slotContainerIds.TryGetValue(slotId, out var containerId))
                    _slotContainerIds[slotId] = containerId = SharedBodySystem.GetPartSlotContainerId(slotId);

                if (!_containers.TryGetContainer(uid, containerId, out var container, manager))
                    continue;

                var contained = container.ContainedEntities;
                for (var j = 0; j < contained.Count; j++)
                {
                    if (_partQuery.TryComp(contained[j], out var child))
                        into.Add((contained[j], child));
                }
            }
        }
    }

    /// <summary>The wounds on a part, as <c>WoundSystem.GetWounds</c> yields them, into a reused list.</summary>
    private void GetWounds(EntityUid part, List<Entity<WoundComponent>> into)
    {
        into.Clear();
        if (!_containerQuery.TryComp(part, out var manager) ||
            !_containers.TryGetContainer(part, WoundableComponent.ContainerId, out var container, manager))
            return;

        var contained = container.ContainedEntities;
        for (var i = 0; i < contained.Count; i++)
        {
            if (_woundQuery.TryComp(contained[i], out var wound))
                into.Add((contained[i], wound));
        }
    }

    private static bool Same<TKey, TLook>(Dictionary<TKey, TLook> current, Dictionary<TKey, TLook> next)
        where TKey : notnull
        where TLook : struct, Enum
    {
        if (current.Count != next.Count)
            return false;

        foreach (var (layer, look) in next)
        {
            if (!current.TryGetValue(layer, out var existing) || !EqualityComparer<TLook>.Default.Equals(existing, look))
                return false;
        }

        return true;
    }
}
