using Content.Server._FarHorizons.Power.Generation.FissionGenerator;
using Content.Server.Ame.Components;
using Content.Server.Fluids.Components;
using Content.Server.Power.Generator;
using Content.Shared._FarHorizons.Power.Generation.FissionGenerator;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared.Ame.Components;
using Content.Shared.Charges.Systems;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Doors.Components;
using Content.Shared.Materials;
using Content.Shared.Mobs.Components;
using Content.Shared.Prying.Components;
using Content.Shared.Repairable;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Meets a mob's needs as a player would: of the means a need lists, the cheapest the mob can have, counting the walk to
/// fetch it. Crew jobs and steering ask it directly; a mob with <see cref="MobNeedsComponent"/> can post a need it has
/// to fetch for, and its HTN fetches it (<c>WGNumobNeedCompound</c>).
/// </summary>
public sealed partial class MobNeedSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobBarkSystem _bark = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobItemUseSystem _items = default!;
    [Dependency] private MobRoomsSystem _rooms = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private SharedChargesSystem _charges = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>How long an answer stands for the same mob, need and target.</summary>
    private static readonly TimeSpan AnswerAge = TimeSpan.FromSeconds(2);

    private const int AnswerCap = 4096;

    private readonly Dictionary<(EntityUid Mob, ProtoId<MobNeedPrototype> Need, EntityUid? Target, bool Fetch),
        (bool Found, MobNeedMet Met, TimeSpan Until)> _answers = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShipRepairToolComponent, MobItemCandidateEvent>(OnRepairToolCandidate);
        SubscribeLocalEvent<SprayComponent, MobItemCandidateEvent>(OnSprayCandidate);
        SubscribeLocalEvent<AmeFuelContainerComponent, MobItemCandidateEvent>(OnJarCandidate);
    }

    private void OnRepairToolCandidate(Entity<ShipRepairToolComponent> ent, ref MobItemCandidateEvent args)
    {
        if (args.Query.Need != null && (HasComp<MobStateComponent>(ent) || _charges.IsEmpty(ent.Owner)))
            args.Cancelled = true;
    }

    private void OnSprayCandidate(Entity<SprayComponent> ent, ref MobItemCandidateEvent args)
    {
        if (args.Query.Need != null
            && (!_solutions.TryGetSolution(ent.Owner, SprayComponent.SolutionName, out _, out var solution)
                || solution.Volume <= 0))
            args.Cancelled = true;
    }

    private void OnJarCandidate(Entity<AmeFuelContainerComponent> ent, ref MobItemCandidateEvent args)
    {
        if (args.Query.Need != null && ent.Comp.FuelAmount <= 0)
            args.Cancelled = true;
    }

    /// <summary>
    /// The cheapest means of meeting the need: an item the mob carries at its cost, one it would fetch at its cost
    /// plus the walk, or its bare hands. False when it has no way at all.
    /// </summary>
    /// <param name="fetch">Whether items away from the mob count, or only what it carries and its bare hands.</param>
    /// <param name="skip">The caller's own reason to pass an item over, such as another job using it.</param>
    public bool TryMeet(EntityUid mob, ProtoId<MobNeedPrototype> need, EntityUid? target, out MobNeedMet met,
        bool fetch = true, Func<EntityUid, bool>? skip = null)
    {
        met = default;
        if (!_proto.TryIndex(need, out var proto))
            return false;

        // Asked again within a moment, as crew jobs do several times a pass, it gives the same answer.
        var now = _timing.CurTime;
        var key = (mob, need, target, fetch);
        if (_answers.TryGetValue(key, out var known) && now < known.Until
            && (known.Met.Item is not { } kept || Exists(kept)))
        {
            met = known.Met;
            return known.Found;
        }

        var use = CompOrNull<MobItemUseComponent>(mob);
        var best = float.MaxValue;
        for (var index = 0; index < proto.Means.Count; index++)
        {
            var means = proto.Means[index];
            if (means.Cost >= best)
                continue;

            if (means.Bare)
            {
                if (proto.Fit == MobNeedFit.Pry && target is { } door && Powered(door))
                {
                    Pass(mob, need, index, "the door has power");
                    continue;
                }

                met = new MobNeedMet(null, means.Cost, false, index);
                best = means.Cost;
                continue;
            }

            if (means.Whitelist is not { } whitelist)
                continue;

            // A means whose fetch just failed is left a while, so the next try takes another way.
            if (!_errands.MayRetry(mob, (need, target, index)))
            {
                Pass(mob, need, index, "held after a failed fetch");
                continue;
            }

            var query = new MobItemQuery(whitelist, MobItemSources.Carried, Need: need,
                Fits: item => Fits(proto, means, target, item, skip));
            if (_items.TryFindItem(mob, query, out var item))
            {
                met = new MobNeedMet(item, means.Cost, true, index);
                best = means.Cost;
                continue;
            }

            // A means left behind the very door the need would open can't be had through it.
            var loose = query with
            {
                Sources = MobItemSources.Anywhere,
                Fits = candidate => Fits(proto, means, target, candidate, skip) && !BehindTarget(mob, candidate, target),
            };
            if (!fetch || use == null || !_items.TryFindLoose((mob, use), loose, out item))
            {
                Pass(mob, need, index, fetch ? "none found" : "none carried");
                continue;
            }

            var score = means.Cost + Walk(mob, item, target);
            if (score >= best)
            {
                Pass(mob, need, index, $"{ToPrettyString(item)} dearer at {score:0.0}");
                continue;
            }

            met = new MobNeedMet(item, score, false, index);
            best = score;
        }

        var found = best < float.MaxValue;
        var changed = !_answers.TryGetValue(key, out var last) || last.Found != found || last.Met.Item != met.Item
                      || last.Met.Means != met.Means;
        if (_answers.Count >= AnswerCap)
            _answers.Clear();
        _answers[key] = (found, met, now + AnswerAge);
        if (_numob.Tracing && found && changed)
        {
            var how = met.Item is { } item
                ? $"{ToPrettyString(item)} {(met.Carried ? "carried" : "to fetch")}"
                : "bare hands";
            _numob.TraceNote(mob, "need", $"{need}: {how}, cost {met.Score:0.0}");
        }

        return found;
    }

    /// <summary>Whether the target is a door and the only way to the item goes through it.</summary>
    private bool BehindTarget(EntityUid mob, EntityUid item, EntityUid? target)
    {
        return target is { } door && HasComp<DoorComponent>(door)
            && _rooms.NoWayPast(mob, _transform.GetMapCoordinates(mob),
                _transform.GetMapCoordinates(_items.ReachPoint(item)), door);
    }

    /// <summary>The walk a fetch costs, in tiles: to the item, then on to what the need is about.</summary>
    private float Walk(EntityUid mob, EntityUid item, EntityUid? target)
    {
        var own = _transform.GetMapCoordinates(mob);
        var at = _transform.GetMapCoordinates(item);
        var walk = (at.Position - own.Position).Length() + _rooms.Detour(mob, own, at);
        if (target is not { } on || !Exists(on))
            return walk;

        var goal = _transform.GetMapCoordinates(on);
        return goal.MapId == at.MapId
            ? walk + (goal.Position - at.Position).Length() + _rooms.Detour(mob, at, goal)
            : walk;
    }

    private void Pass(EntityUid mob, ProtoId<MobNeedPrototype> need, int means, string why)
    {
        if (_numob.Tracing)
            _numob.TraceNote(mob, "need", $"{need}: means {means} passed over, {why}");
    }

    /// <summary>Whether the item does for this means of the need, on its target if it has one.</summary>
    private bool Fits(MobNeedPrototype need, MobNeedMeans means, EntityUid? target, EntityUid item,
        Func<EntityUid, bool>? skip)
    {
        if (skip != null && skip(item))
            return false;

        if (means.Qualities.Count > 0 && !HasAnyQuality(item, means.Qualities))
            return false;

        if (target is not { } on)
            return true;

        return need.Fit switch
        {
            MobNeedFit.Repair => !TryComp<RepairableComponent>(on, out var repair)
                                 || HasAnyQuality(item, repair.Qualities),
            MobNeedFit.Fuel => Fuels(on, item),
            MobNeedFit.Touch => Touches(on, item),
            MobNeedFit.Pry => !Powered(on) || TryComp<PryingComponent>(item, out var prying) && prying.PryPowered,
            _ => true,
        };
    }

    private bool HasAnyQuality(EntityUid item, List<ProtoId<ToolQualityPrototype>> qualities)
    {
        foreach (var quality in qualities)
        {
            if (_tools.HasQuality(item, quality))
                return true;
        }

        return false;
    }

    private bool HasAnyQuality(EntityUid item, string[] qualities)
    {
        foreach (var quality in qualities)
        {
            if (_tools.HasQuality(item, quality))
                return true;
        }

        return false;
    }

    /// <summary>Whether the door is an airlock with power, which only a tool made for it pries.</summary>
    private bool Powered(EntityUid door)
    {
        return TryComp<AirlockComponent>(door, out var airlock) && airlock.Powered;
    }

    /// <summary>Whether the machine burns or takes the item as fuel.</summary>
    private bool Fuels(EntityUid machine, EntityUid item)
    {
        if (TryComp<SolidFuelGeneratorAdapterComponent>(machine, out var solid))
        {
            return TryComp<PhysicalCompositionComponent>(item, out var composition)
                   && composition.MaterialComposition.ContainsKey(solid.FuelMaterial);
        }

        if (TryComp<ChemicalFuelGeneratorAdapterComponent>(machine, out var chemical))
        {
            if (!_solutions.TryGetDrainableSolution(item, out _, out var solution))
                return false;

            foreach (var reagent in chemical.Reagents.Keys)
            {
                if (solution.GetTotalPrototypeQuantity(reagent.Id) > 0)
                    return true;
            }

            return false;
        }

        if (HasComp<AmeControllerComponent>(machine))
            return HasComp<AmeFuelContainerComponent>(item);

        return HasComp<NuclearReactorComponent>(machine)
               && TryComp<ReactorPartComponent>(item, out var part)
               && part.HasRodType(ReactorPartComponent.RodTypes.FuelRod);
    }

    /// <summary>Whether the item holds a reagent the target reacts to on touch.</summary>
    private bool Touches(EntityUid target, EntityUid item)
    {
        if (!TryComp<ReactiveComponent>(target, out var reactive))
            return false;

        foreach (var (_, solution) in _solutions.EnumerateSolutions(item))
        {
            foreach (var quantity in solution.Comp.Solution.Contents)
            {
                if (!_proto.TryIndex<ReagentPrototype>(quantity.Reagent.Prototype, out var reagent))
                    continue;

                if (reagent.ReactiveEffects is { } effects && reactive.ReactiveGroups is { } groups)
                {
                    foreach (var group in effects.Keys)
                    {
                        if (groups.TryGetValue(group, out var methods) && methods.Contains(ReactionMethod.Touch))
                            return true;
                    }
                }

                if (reactive.Reactions is { } reactions)
                {
                    foreach (var entry in reactions)
                    {
                        if (entry.Methods.Contains(ReactionMethod.Touch) && entry.Reagents?.Contains(reagent.ID) == true)
                            return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Posts a need the mob has to fetch for, such as a prying tool for a dead door. Its HTN fetches the means and the
    /// task it was on plans again. False for a mob that can't fetch for needs.
    /// </summary>
    public bool Post(EntityUid mob, ProtoId<MobNeedPrototype> need, EntityUid? target)
    {
        if (!TryComp<MobNeedsComponent>(mob, out var needs))
            return false;

        needs.Posted.RemoveAll(posted => posted.Need == need);
        needs.Posted.Add(new MobPostedNeed(need, target, _timing.CurTime + needs.PostTime));
        if (_numob.Tracing)
            _numob.TraceNote(mob, "need", $"posted {need}{(target is { } on ? $" for {ToPrettyString(on)}" : "")}");
        return true;
    }

    /// <summary>Drops the mob's remembered answers, after something that changes them.</summary>
    private void Forget(EntityUid mob)
    {
        foreach (var key in _answers.Keys)
        {
            if (key.Mob == mob)
                _answers.Remove(key);
        }
    }

    /// <summary>Whether the mob has a posted need still standing.</summary>
    public bool HasPosted(Entity<MobNeedsComponent?> mob)
    {
        if (!Resolve(mob, ref mob.Comp, false))
            return false;

        var now = _timing.CurTime;
        var posted = mob.Comp.Posted;
        for (var i = posted.Count - 1; i >= 0; i--)
        {
            if (now >= posted[i].Until || posted[i].Target is { } on && !Exists(on))
                posted.RemoveAt(i);
        }

        return posted.Count > 0;
    }

    /// <summary>
    /// The item to fetch for the first posted need that has one away from the mob. A need it already meets, by what it
    /// carries or by hand, is struck off.
    /// </summary>
    public bool TryGetFetch(Entity<MobNeedsComponent?> mob, out EntityUid item)
    {
        item = default;
        if (!Resolve(mob, ref mob.Comp, false) || !HasPosted(mob))
            return false;

        var needs = mob.Comp!;
        var kept = needs.Fetching;
        var keptItem = needs.FetchingItem;
        needs.Fetching = null;
        needs.FetchingItem = null;
        for (var i = 0; i < needs.Posted.Count;)
        {
            var posted = needs.Posted[i];
            if (!TryMeet(mob, posted.Need, posted.Target, out var met) || met.Item is not { } found || met.Carried)
            {
                needs.Posted.RemoveAt(i);
                continue;
            }

            // The item it was already after is kept unless the new one is clearly nearer.
            if (kept == posted.Need && keptItem is { } old && old != found && Exists(old) && _items.IsFree(mob, old)
                && _errands.Free(mob, old) && !_errands.Rejected(mob, old)
                && Walk(mob, old, posted.Target) - needs.SwitchMargin < Walk(mob, found, posted.Target))
                found = old;
            else
                needs.FetchingMeans = met.Means;

            needs.Fetching = posted.Need;
            needs.FetchingItem = found;
            needs.FetchingTarget = posted.Target;
            item = found;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Notes that the mob's fetch failed: the means is left for a while, so its next try takes another, such as its
    /// bare hands.
    /// </summary>
    public void FetchFailed(Entity<MobNeedsComponent?> mob)
    {
        if (!Resolve(mob, ref mob.Comp, false) || mob.Comp.Fetching is not { } need)
            return;

        _errands.HoldRetry(mob, (need, mob.Comp.FetchingTarget, mob.Comp.FetchingMeans), mob.Comp.MeansHold);
        Forget(mob);
        mob.Comp.Fetching = null;
        mob.Comp.FetchingItem = null;
        _bark.TryBark(mob, MobBarkKind.GiveUp);
        if (_numob.Tracing)
            _numob.TraceNote(mob, "need", $"{need}: fetch failed, means {mob.Comp.FetchingMeans} held");
    }

    /// <summary>Whether the mob's current fetch is for this need.</summary>
    public bool IsFetching(Entity<MobNeedsComponent?> mob, ProtoId<MobNeedPrototype> need)
    {
        return Resolve(mob, ref mob.Comp, false) && mob.Comp.Fetching == need;
    }

    /// <summary>Strikes off the need the mob just fetched for.</summary>
    public void Met(Entity<MobNeedsComponent?> mob)
    {
        if (!Resolve(mob, ref mob.Comp, false) || mob.Comp.Fetching is not { } need)
            return;

        mob.Comp.Posted.RemoveAll(posted => posted.Need == need);
        mob.Comp.Fetching = null;
        mob.Comp.FetchingItem = null;
    }
}

/// <summary>
/// The means a need is met by: an item, carried or to fetch, or none for bare hands; its cost with the walk; and its
/// place in the need's list.
/// </summary>
public readonly record struct MobNeedMet(EntityUid? Item, float Score, bool Carried, int Means = 0);
