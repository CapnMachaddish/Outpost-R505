using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Server._NF.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.Drydock;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Part rating refits (<see cref="WGPartRatingRefit"/>): a category of ship machines whose stock parts are swapped for
/// higher-rated ones. Each part is a unit.
/// </summary>
public sealed partial class WGPartRefitSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private LazyParts.WGLazyPartsSystem _lazyParts = default!;

    /// <summary>Replacement part prototype for a (part type, rating) pair.</summary>
    private readonly Dictionary<(string Part, int Rating), EntProtoId> _replacements = new();

    /// <summary>Replacement part prototypes at a rating some refit tier installs.</summary>
    private readonly HashSet<string> _replacementIds = new();

    /// <summary>Part pairs already reported as missing a replacement, so each is logged once.</summary>
    private readonly HashSet<(string Part, int Rating)> _warned = new();

    /// <summary>The ship whose anchored machines are held in <see cref="_held"/>, while a console's state is built.</summary>
    private EntityUid? _heldShip;
    private readonly List<EntityUid> _held = new();
    private readonly HashSet<Entity<MachineComponent>> _found = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<WGRefitSurveyEvent<WGPartRatingRefit>>(OnSurvey);
        SubscribeLocalEvent<WGRefitProspectEvent<WGPartRatingRefit>>(OnProspect);
        SubscribeLocalEvent<WGRefitApplyEvent<WGPartRatingRefit>>(OnApply);
        RebuildReplacements();
    }

    /// <summary>Counts each covered machine's parts at the tier, and lists the machines with parts below it.</summary>
    private void OnSurvey(WGRefitSurveyEvent<WGPartRatingRefit> args)
    {
        var survey = args.Survey;
        var rating = args.Effect.Ratings[survey.Tier - 1];
        var machines = new List<EntityUid>();
        GetMachines(survey.Ship, args.Effect, machines);
        foreach (var uid in machines)
        {
            WGRefitTarget? target = null;
            foreach (var (type, partRating, count) in InstalledParts(uid))
            {
                if (partRating >= rating)
                {
                    survey.UnitsAtTier += count;
                    continue;
                }

                if (!_replacements.ContainsKey((type, rating)))
                    continue;

                target ??= new WGRefitTarget(uid, Transform(uid).LocalPosition, survey.Tier);
                target.Lacking[TierOf(args.Effect, partRating)] += count;
            }

            if (target != null)
                survey.Below.Add(target);
        }
    }

    /// <summary>Counts a covered machine prototype's stock parts, from its board, by the tier they reach.</summary>
    private void OnProspect(WGRefitProspectEvent<WGPartRatingRefit> args)
    {
        var prospect = args.Prospect;
        var rating = args.Effect.Ratings[prospect.Lacking.Length - 1];
        foreach (var (type, partRating, count) in StockParts(prospect.Prototype, args.Effect))
        {
            if (partRating < rating && _replacements.ContainsKey((type, rating)))
                prospect.Lacking[TierOf(args.Effect, partRating)] += count;
        }
    }

    /// <summary>
    /// The parts a refit to a tier replaces, on a machine or on a stock rebuild of a prototype, by part type and the
    /// tier each reaches. Empty for other refit kinds or machines the line doesn't cover.
    /// </summary>
    public List<WGRefitPart> PartsBelow(WGShipRefitPrototype refit, int tier, EntityUid? machine, EntProtoId? prototype)
    {
        var result = new List<WGRefitPart>();
        if (refit.Effect is not WGPartRatingRefit effect || tier < 1 || tier > effect.Ratings.Count)
            return result;

        IEnumerable<(string, int, int)> parts;
        if (machine is { } uid)
            parts = IsCovered(uid, effect) ? InstalledParts(uid) : [];
        else if (prototype is { } proto)
            parts = StockParts(proto, effect);
        else
            return result;

        var rating = effect.Ratings[tier - 1];
        foreach (var (type, partRating, count) in parts)
        {
            if (partRating < rating && _replacements.TryGetValue((type, rating), out var replacement))
                result.Add(new WGRefitPart(replacement, TierOf(effect, partRating), count));
        }

        return result;
    }

    /// <summary>Whether a prototype is the part some refit tier installs.</summary>
    public bool IsReplacement(string prototype)
    {
        return _replacementIds.Contains(prototype);
    }

    /// <summary>A machine's installed parts as (type, rating, count).</summary>
    private IEnumerable<(string Type, int Rating, int Count)> InstalledParts(EntityUid machine)
    {
        foreach (var part in _construction.GetAllParts(machine))
        {
            yield return (part.Part.PartType.Id, part.Part.Rating, part.Quantity());
        }
    }

    /// <summary>A covered machine prototype's stock parts, from its board, as (type, rating, count).</summary>
    private IEnumerable<(string Type, int Rating, int Count)> StockParts(EntProtoId prototype, WGPartRatingRefit effect)
    {
        if (!_prototype.TryIndex(prototype, out var proto) || !Covers(proto, effect) ||
            !proto.TryComp<MachineComponent>(out var machine, Factory) || machine.Board is not { } boardId ||
            !_prototype.TryIndex<EntityPrototype>(boardId.Id, out var boardProto) ||
            !boardProto.TryComp<MachineBoardComponent>(out var board, Factory))
        {
            yield break;
        }

        foreach (var (partType, amount) in board.Requirements)
        {
            var stock = machine.PartOverrides.TryGetValue(partType, out var overridden)
                ? overridden
                : _prototype.Index<MachinePartPrototype>(partType).StockPartPrototype;
            if (_prototype.TryIndex(stock, out var stockProto) &&
                stockProto.TryComp<MachinePartComponent>(out var part, Factory))
                yield return (partType.Id, part.Rating, amount);
        }
    }

    private void OnApply(WGRefitApplyEvent<WGPartRatingRefit> args)
    {
        if (IsCovered(args.Target, args.Effect))
            ApplyRating(args.Target, args.Effect.Ratings[args.Tier - 1]);
    }

    /// <summary>
    /// Finds a ship's machines once for all the surveys until <see cref="Release"/>. Nothing may be built or removed
    /// aboard in between.
    /// </summary>
    public void Hold(EntityUid ship)
    {
        FindMachines(ship);
        _heldShip = ship;
    }

    /// <summary>Forgets the machines <see cref="Hold"/> found.</summary>
    public void Release()
    {
        _heldShip = null;
        _held.Clear();
    }

    /// <summary>Collects the covered machines anchored on a ship.</summary>
    private void GetMachines(EntityUid ship, WGPartRatingRefit effect, List<EntityUid> result)
    {
        var held = _heldShip == ship;
        if (!held)
        {
            _heldShip = null;
            FindMachines(ship);
        }

        foreach (var uid in _held)
        {
            if (IsCovered(uid, effect))
                result.Add(uid);
        }

        if (!held)
            _held.Clear();
    }

    /// <summary>Lists the machines anchored on a ship in <see cref="_held"/>.</summary>
    private void FindMachines(EntityUid ship)
    {
        _held.Clear();
        if (!TryComp<MapGridComponent>(ship, out var grid))
            return;

        _found.Clear();
        _lookup.GetLocalEntitiesIntersecting(ship, grid.LocalAABB, _found);
        foreach (var ent in _found)
        {
            var xform = Transform(ent);
            if (xform.ParentUid == ship && xform.Anchored)
                _held.Add(ent.Owner);
        }

        _found.Clear();
    }

    /// <summary>The tier a machine's lowest-rated part reaches on a refit line; 0 is stock.</summary>
    public int GetTier(EntityUid machine, WGShipRefitPrototype refit)
    {
        if (refit.Effect is not WGPartRatingRefit effect || !HasComp<MachineComponent>(machine))
            return 0;

        var rating = int.MaxValue;
        foreach (var part in _construction.GetAllParts(machine))
        {
            rating = Math.Min(rating, part.Part.Rating);
        }

        return rating == int.MaxValue ? 0 : TierOf(effect, rating);
    }

    /// <summary>Swaps a machine's parts rated below a rating for parts of that rating.</summary>
    private void ApplyRating(EntityUid machine, int rating)
    {
        if (!TryComp<MachineComponent>(machine, out var comp))
            return;

        _lazyParts.Make(machine);
        var coords = Transform(machine).Coordinates;
        var changed = false;
        foreach (var part in new List<EntityUid>(comp.PartContainer.ContainedEntities))
        {
            if (!TryComp<MachinePartComponent>(part, out var partComp) || partComp.Rating >= rating)
                continue;

            var key = (partComp.PartType.Id, rating);
            if (!_replacements.TryGetValue(key, out var replacement))
            {
                if (_warned.Add(key))
                    Log.Warning($"No stock machine part of type {key.Item1} at rating {key.Item2} for drydock refit.");
                continue;
            }

            var count = PartCount(part);
            _container.Remove(part, comp.PartContainer);
            QueueDel(part);

            for (var i = 0; i < count; i++)
            {
                _container.Insert(SpawnAttachedTo(replacement, coords), comp.PartContainer);
            }

            changed = true;
        }

        if (changed)
            _construction.RefreshParts(machine, comp);
    }

    /// <summary>The tier a part rating reaches on a refit line: how many leading tiers it meets.</summary>
    private static int TierOf(WGPartRatingRefit effect, int rating)
    {
        var tier = 0;
        while (tier < effect.Ratings.Count && effect.Ratings[tier] <= rating)
        {
            tier++;
        }

        return tier;
    }

    /// <summary>Whether an entity is a machine with parts of the category a refit covers.</summary>
    private bool IsCovered(EntityUid uid, WGPartRatingRefit effect)
    {
        if (!HasComp<MachineComponent>(uid) || _construction.GetAllParts(uid).Count == 0)
            return false;

        return effect.Target switch
        {
            WGPartRefitTarget.LinearThruster => TryComp<ThrusterComponent>(uid, out var linear) && linear.Type == ThrusterType.Linear,
            WGPartRefitTarget.Gyroscope => TryComp<ThrusterComponent>(uid, out var angular) && angular.Type == ThrusterType.Angular,
            WGPartRefitTarget.Power => HasComp<UpgradeBatteryComponent>(uid)
                                       || HasComp<UpgradePowerSupplierComponent>(uid)
                                       || HasComp<UpgradePowerSupplyRampingComponent>(uid),
            _ => false,
        };
    }

    /// <summary>Whether a prototype is a machine of the category a refit covers.</summary>
    private bool Covers(EntityPrototype proto, WGPartRatingRefit effect)
    {
        return effect.Target switch
        {
            WGPartRefitTarget.LinearThruster => proto.TryComp<ThrusterComponent>(out var linear, Factory) && linear.Type == ThrusterType.Linear,
            WGPartRefitTarget.Gyroscope => proto.TryComp<ThrusterComponent>(out var angular, Factory) && angular.Type == ThrusterType.Angular,
            WGPartRefitTarget.Power => proto.TryComp<UpgradeBatteryComponent>(out _, Factory)
                                       || proto.TryComp<UpgradePowerSupplierComponent>(out _, Factory)
                                       || proto.TryComp<UpgradePowerSupplyRampingComponent>(out _, Factory),
            _ => false,
        };
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>() || args.WasModified<WGShipRefitPrototype>())
            RebuildReplacements();
    }

    /// <summary>Maps each (part type, rating) to a stock part prototype, preferring "StockPart" IDs for determinism.</summary>
    private void RebuildReplacements()
    {
        _replacements.Clear();
        var machinePartName = Factory.GetComponentName<MachinePartComponent>();

        foreach (var proto in _prototype.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || !proto.Components.TryGetValue(machinePartName, out var entry))
                continue;

            var part = (MachinePartComponent) entry.Component;
            var key = (part.PartType.Id, part.Rating);
            if (!_replacements.TryGetValue(key, out var existing) || PrefersOver(proto.ID, existing.Id))
                _replacements[key] = proto.ID;
        }

        var ratings = new HashSet<int>();
        foreach (var refit in _prototype.EnumeratePrototypes<WGShipRefitPrototype>())
        {
            if (refit.Effect is WGPartRatingRefit effect)
                ratings.UnionWith(effect.Ratings);
        }

        _replacementIds.Clear();
        foreach (var ((_, rating), id) in _replacements)
        {
            if (ratings.Contains(rating))
                _replacementIds.Add(id);
        }
    }

    private static bool PrefersOver(string candidate, string existing)
    {
        var candidateStock = candidate.EndsWith("StockPart", StringComparison.Ordinal);
        var existingStock = existing.EndsWith("StockPart", StringComparison.Ordinal);
        if (candidateStock != existingStock)
            return candidateStock;

        return string.CompareOrdinal(candidate, existing) < 0;
    }

    /// <summary>Parts in a part entity: its stack count, or 1 when it doesn't stack.</summary>
    private int PartCount(EntityUid part)
    {
        return TryComp<StackComponent>(part, out var stack) ? stack.Count : 1;
    }

}

/// <summary>Parts of one type a refit replaces: the part it installs, the tier they reach now, and how many.</summary>
public readonly record struct WGRefitPart(EntProtoId Replacement, int Reached, int Count);
