using System.Linq;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Body.Part;
using Content.Shared._WG.Moyo;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Prototypes;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// Grows a Moyo's lost limbs back. The missing slot nearest the trunk grows first, only while the body is full of
/// deep-blue, and the growth uses deep-blue up as it goes; the body says when a part starts, stalls and finishes. The
/// membrane seals a stump once it stops bleeding, so no stump goes bad, and a regrown part wears the markings the lost
/// one did, fading in over a minute. A Moyo part put on by hand with none of its own, such as a head grown hollow,
/// wears them at once.
/// </summary>
public sealed partial class WGMoyoRegrowthSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MarkingManager _markingManager = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private WoundSystem _wounds = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private TimeSpan _next;

    /// <summary>Set while a regrown part goes on: the growth dresses it itself, and fades it in.</summary>
    private bool _finishing;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoRegrowthComponent, BodyPartRemovedEvent>(OnPartRemoved);
        SubscribeLocalEvent<WGMoyoRegrowthComponent, BodyPartAddedEvent>(OnPartAdded);
    }

    private void OnPartRemoved(Entity<WGMoyoRegrowthComponent> ent, ref BodyPartRemovedEvent args)
    {
        ent.Comp.Lost.Add(args.Slot);
    }

    /// <summary>Notes a Moyo part put back by hand where one was lost; <see cref="Dress"/> gives it its markings.</summary>
    private void OnPartAdded(Entity<WGMoyoRegrowthComponent> ent, ref BodyPartAddedEvent args)
    {
        if (!ent.Comp.Lost.Remove(args.Slot) || _finishing || !HasComp<WGMoyoTissueComponent>(args.Part))
            return;

        ent.Comp.Attached.Add(args.Part);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var seconds = (float) Interval.TotalSeconds;

        var query = EntityQueryEnumerator<WGMoyoRegrowthComponent, BodyComponent, BloodstreamComponent>();
        while (query.MoveNext(out var uid, out var regrowth, out var body, out var blood))
        {
            // Dead or alive: a head goes back onto a dead body.
            Dress((uid, regrowth));
            if (!_mobState.IsAlive(uid))
                continue;

            Snapshot((uid, regrowth), body);
            SealStumps((uid, regrowth), body);
            Grow((uid, regrowth), body, blood, seconds);
            Fade((uid, regrowth), seconds);
        }
    }

    /// <summary>Puts this many seconds of growth into the body's first missing limb, if it has the deep-blue for it.</summary>
    public void Grow(Entity<WGMoyoRegrowthComponent> ent, BodyComponent body, BloodstreamComponent blood, float seconds)
    {
        var regrowth = ent.Comp;
        if (FindMissing(ent, body) is not { } missing)
        {
            regrowth.Growing = null;
            regrowth.Progress = 0f;
            regrowth.Starved = false;
            return;
        }

        if (regrowth.Growing != missing.Slot)
        {
            regrowth.Growing = missing.Slot;
            regrowth.Progress = 0f;
            regrowth.Starved = false;
        }

        var part = Loc.GetString($"wg-moyo-regrowth-part-{missing.Slot.Replace(' ', '-')}");
        if (_blood.GetBloodLevelPercentage(ent, blood) < regrowth.MinBloodLevel ||
            !_solutions.ResolveSolution(ent.Owner, blood.BloodSolutionName, ref blood.BloodSolution))
        {
            // Said once per stall, so a body that bled out knows the growth is waiting and not broken.
            if (!regrowth.Starved)
            {
                regrowth.Starved = true;
                _popup.PopupEntity(Loc.GetString(regrowth.Progress > 0f ? "wg-moyo-regrowth-stalled" : "wg-moyo-regrowth-starved", ("part", part)),
                    ent, ent, PopupType.SmallCaution);
            }

            return;
        }

        if (regrowth.Progress <= 0f)
        {
            _popup.PopupEntity(Loc.GetString("wg-moyo-regrowth-start", ("part", part),
                ("minutes", (int) MathF.Round(regrowth.Slots[missing.Slot] / 60f))), ent, ent);
        }
        else if (regrowth.Starved)
            _popup.PopupEntity(Loc.GetString("wg-moyo-regrowth-resumed", ("part", part)), ent, ent);

        regrowth.Starved = false;

        // Used up, not spilled: the deep-blue goes into the new tissue.
        _solutions.SplitSolution(blood.BloodSolution.Value, FixedPoint2.New(regrowth.BloodPerSecond * seconds));
        regrowth.Progress += seconds;
        if (regrowth.Progress < regrowth.Slots[missing.Slot])
            return;

        regrowth.Growing = null;
        regrowth.Progress = 0f;
        Finish(ent, missing.Parent, missing.Slot, missing.Part, part);
    }

    /// <summary>The first regrowable slot with nothing in it whose parent part is there, the trunk's own first.</summary>
    private (EntityUid Parent, string Slot, EntProtoId Part)? FindMissing(Entity<WGMoyoRegrowthComponent> ent, BodyComponent body)
    {
        if (body.Prototype is not { } id || !_prototypes.TryIndex(id, out BodyPrototype? prototype) ||
            body.RootContainer.ContainedEntity is not { } root)
            return null;

        var frontier = new Queue<(string Slot, EntityUid Part)>();
        var seen = new HashSet<string> { prototype.Root };
        frontier.Enqueue((prototype.Root, root));
        while (frontier.TryDequeue(out var current))
        {
            if (!prototype.Slots.TryGetValue(current.Slot, out var slot))
                continue;

            foreach (var connection in slot.Connections.Order())
            {
                if (!seen.Add(connection) || !prototype.Slots.TryGetValue(connection, out var child))
                    continue;

                if (_containers.TryGetContainer(current.Part, SharedBodySystem.GetPartSlotContainerId(connection), out var container) &&
                    container.ContainedEntities.Count > 0)
                {
                    frontier.Enqueue((connection, container.ContainedEntities[0]));
                    continue;
                }

                if (child.Part is { } part && ent.Comp.Slots.ContainsKey(connection))
                    return (current.Part, connection, part);
            }
        }

        return null;
    }

    private void Finish(Entity<WGMoyoRegrowthComponent> ent, EntityUid parent, string slot, EntProtoId prototype, string partName)
    {
        var body = ent.Owner;
        var part = SpawnAttachedTo(prototype, Transform(body).Coordinates);
        _finishing = true;
        var attached = TryComp(part, out BodyPartComponent? component) &&
                       _body.TryCreatePartSlotAndAttach(parent, slot, part, component.PartType, child: component);
        _finishing = false;
        if (!attached || component == null)
        {
            QueueDel(part);
            return;
        }

        // The limb is back: the damage its loss left on the stump goes with it, one loss at a time.
        if (TryComp(body, out WoundHostComponent? host))
        {
            var consequence = _wounds.GetWounds(parent).FirstOrDefault(wound => wound.Comp.Prototype == host.AmputationConsequenceWound);
            if (consequence.Owner.IsValid())
                _wounds.RemoveWound((consequence.Owner, consequence.Comp));
        }

        Restore(ent, part, component, fade: true);
        _popup.PopupEntity(Loc.GetString("wg-moyo-regrowth-done", ("part", partName)), body, body, PopupType.Medium);
    }

    /// <summary>
    /// The membrane closes over every stump that has stopped bleeding: the wound is marked sealed, so Wolfmed's
    /// infection never takes hold in it (WolfmedSealedWoundComponent), and any that had is gone with the seal.
    /// </summary>
    public void SealStumps(Entity<WGMoyoRegrowthComponent> ent, BodyComponent body)
    {
        if (!TryComp(ent, out WoundHostComponent? host))
            return;

        foreach (var (part, _) in _body.GetBodyChildren(ent, body))
        {
            foreach (var wound in _wounds.GetWounds(part))
            {
                if (wound.Comp.Prototype != host.DismembermentWound || HasComp<WolfmedSealedWoundComponent>(wound) ||
                    TryComp(wound, out WoundBleedingComponent? bleeding) && bleeding.CurrentRate > 0f &&
                    bleeding.BleedingSeverity > FixedPoint2.Zero)
                    continue;

                AddComp<WolfmedSealedWoundComponent>(wound);
                RemComp<WolfmedInfectionComponent>(wound);
                _popup.PopupEntity(Loc.GetString("wg-moyo-stump-sealed"), ent, ent);
            }
        }
    }

    /// <summary>
    /// Records the markings on the layer of every part that is there, so a part grown back can wear them: the part
    /// that is lost takes its own record with it, and a fresh part reads a body that no longer shows them.
    /// </summary>
    public void Snapshot(Entity<WGMoyoRegrowthComponent> ent, BodyComponent body)
    {
        if (!TryComp(ent, out HumanoidAppearanceComponent? humanoid))
            return;

        foreach (var (_, part) in _body.GetBodyChildren(ent, body))
        {
            foreach (var layer in Layers(part))
            {
                // A layer still fading in is on record already, with its full colours.
                if (ent.Comp.Fading.Any(fade => fade.Layer == layer))
                    continue;

                var markings = new List<Marking>();
                foreach (var list in humanoid.MarkingSet.Markings.Values)
                {
                    foreach (var marking in list)
                    {
                        if (_markingManager.Markings.TryGetValue(marking.MarkingId, out var prototype) && prototype.BodyPart == layer)
                            markings.Add(new Marking(marking.MarkingId, marking.MarkingColors.ToList()));
                    }
                }

                ent.Comp.Markings[layer] = markings;
            }
        }
    }

    /// <summary>The sprite layers a part answers for: its own, and for a head everything drawn on one (antennae, hair).</summary>
    private static IEnumerable<HumanoidVisualLayers> Layers(BodyPartComponent part)
    {
        if (part.ToHumanoidLayers() is not { } layer)
            return Enumerable.Empty<HumanoidVisualLayers>();

        return part.PartType == BodyPartType.Head ? HumanoidVisualLayersExtension.Sublayers(layer) : new[] { layer };
    }

    /// <summary>
    /// A Moyo part put on bare where one was lost, such as a head grown hollow, wears what its layers had, at once. A
    /// part that brings markings of its own, the Moyo's own head sewn back or another Moyo's limb, keeps those.
    /// </summary>
    public void Dress(Entity<WGMoyoRegrowthComponent> ent)
    {
        if (ent.Comp.Attached.Count == 0)
            return;

        foreach (var part in ent.Comp.Attached)
        {
            if (!TryComp(part, out BodyPartComponent? component) || component.Body != ent.Owner ||
                TryComp(part, out BodyPartAppearanceComponent? worn) && worn.Markings.Values.Any(list => list.Count > 0))
                continue;

            Restore(ent, part, component, fade: false);
        }

        ent.Comp.Attached.Clear();
    }

    /// <summary>
    /// The part wears the markings its layers had and carries them as its own: a regrown one from clear, fading in, a
    /// part put on by hand at once. A head put on by hand has its eyes drawn again too, which losing a head hides.
    /// </summary>
    private void Restore(Entity<WGMoyoRegrowthComponent> ent, EntityUid part, BodyPartComponent partComp, bool fade)
    {
        if (!TryComp(ent, out HumanoidAppearanceComponent? humanoid))
            return;

        if (!fade && partComp.PartType == BodyPartType.Head)
        {
            var head = EnsureComp<BodyPartAppearanceComponent>(part);
            head.EyeColor = humanoid.EyeColor;
            Dirty(part, head);
            _humanoid.SetLayerVisibility((ent.Owner, humanoid), HumanoidVisualLayers.Eyes, true, null);
        }

        foreach (var layer in Layers(partComp))
        {
            if (!ent.Comp.Markings.TryGetValue(layer, out var markings) || markings.Count == 0)
                continue;

            var appearance = EnsureComp<BodyPartAppearanceComponent>(part);
            appearance.Markings[layer] = markings.Select(marking => new Marking(marking.MarkingId, marking.MarkingColors.ToList())).ToList();
            Dirty(part, appearance);
            _humanoid.SetLayerVisibility((ent.Owner, humanoid), layer, true, null);
            foreach (var marking in markings)
            {
                if (!_markingManager.Markings.TryGetValue(marking.MarkingId, out var prototype))
                    continue;

                if (!humanoid.MarkingSet.TryGetMarking(prototype.MarkingCategory, marking.MarkingId, out _))
                {
                    var colors = marking.MarkingColors.Select(color => fade ? color.WithAlpha(0f) : color).ToList();
                    _humanoid.AddMarking(ent, marking.MarkingId, colors, sync: true, forced: true, humanoid);
                }

                if (!fade)
                    continue;

                ent.Comp.Fading.RemoveAll(fading => fading.Id == marking.MarkingId);
                ent.Comp.Fading.Add(new WGMoyoMarkingFade
                {
                    Category = prototype.MarkingCategory,
                    Id = marking.MarkingId,
                    Layer = layer,
                    Colors = marking.MarkingColors.ToList(),
                });
            }
        }
    }

    /// <summary>Brings a regrown part's markings back from clear to their own colours over the fade time.</summary>
    public void Fade(Entity<WGMoyoRegrowthComponent> ent, float seconds)
    {
        if (ent.Comp.Fading.Count == 0 || !TryComp(ent, out HumanoidAppearanceComponent? humanoid))
            return;

        for (var i = ent.Comp.Fading.Count - 1; i >= 0; i--)
        {
            var fade = ent.Comp.Fading[i];
            fade.Elapsed += seconds;
            var alpha = Math.Clamp(fade.Elapsed / ent.Comp.MarkingFadeSeconds, 0f, 1f);
            humanoid.MarkingSet.TryGetMarking(fade.Category, fade.Id, out var marking);
            if (marking != null)
            {
                for (var index = 0; index < fade.Colors.Count && index < marking.MarkingColors.Count; index++)
                    marking.SetColor(index, fade.Colors[index].WithAlpha(fade.Colors[index].A * alpha));
            }

            if (marking == null || alpha >= 1f)
                ent.Comp.Fading.RemoveAt(i);
        }

        Dirty(ent, humanoid);
    }
}
