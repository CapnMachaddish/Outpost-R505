using System.Linq;
using Content.Server._WG.Synthetics;
using Content.Server.Humanoid;
using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._Shitmed.Body.Part;
using Content.Shared._WG.Augments;
using Content.Shared._WG.LegStyle;
using Content.Shared._WG.RaceIpc;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Body.Prototypes;
using Content.Shared.Body.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceIpc;

/// <summary>
/// Maker kits: an IPC, a Synth or a Protogen fits one to its own machine arms or legs, the limbs take the maker's look, and
/// while the whole pair is on and working the body has that maker's habit. Fitting another kit ends the last one's habit
/// and leaves its look.
/// </summary>
public sealed partial class WGIpcMakerSystem : EntitySystem
{
    [Dependency] private AutoSurgeonSystem _autoSurgeon = default!;
    [Dependency] private HumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MarkingManager _markings = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGChassisPanelSystem _panel = default!;
    [Dependency] private WGIpcReadySystem _ready = default!;
    [Dependency] private WolfmedWoundTraitSystem _traits = default!;

    /// <summary>The bodies whose own limbs a kit fits. The Synthetic biotype gives any species the IPC's.</summary>
    private static readonly ProtoId<BodyPrototype>[] MachineBodies = { "IPC", "Synth" };

    /// <summary>The plain prosthetics, picked in the character creator or fitted in surgery, that a kit fits too.</summary>
    private static readonly HashSet<string> PlainLimbs = new()
    {
        "WGAugmentLeftArm",
        "WGAugmentRightArm",
        "WGAugmentLeftLeg",
        "WGAugmentRightLeg",
        "LeftHandCybernetic",
        "RightHandCybernetic",
        "LeftFootCybernetic",
        "RightFootCybernetic",
    };

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private readonly List<Entity<WGIpcHabitComponent>> _active = new();
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGIpcMakerKitComponent, UseInHandEvent>(OnUseKit);
        SubscribeLocalEvent<WGIpcMakerKitComponent, WGFitMakerKitDoAfterEvent>(OnFitted);
        SubscribeLocalEvent<WGIpcMakerKitComponent, ExaminedEvent>(OnKitExamined);
        SubscribeLocalEvent<WGIpcMakerPartComponent, BodyPartComponentsModifyEvent>(OnPartModify);
        SubscribeLocalEvent<WGIpcHabitComponent, BodyPartRemovedEvent>(OnPartRemoved);
        SubscribeLocalEvent<WGIpcMakerPartComponent, ExaminedEvent>(OnPartExamined);
        InitializeHabits();
    }

    #region Fitting

    private void OnUseKit(Entity<WGIpcMakerKitComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryStartFitting(ent, args.User);
    }

    /// <summary>Starts fitting a kit to its user's own limbs, or says why not.</summary>
    public bool TryStartFitting(Entity<WGIpcMakerKitComponent> kit, EntityUid user)
    {
        if (!HasComp<WGIpcHabitComponent>(user))
        {
            _ready.Tell(user, "wg-ipc-maker-refuse-not-ipc");
            return false;
        }

        if (_ready.Refuses(user))
            return false;

        if (Refusal(user, kit.Comp.Maker) is { } reason)
        {
            _ready.Tell(user, reason);
            return false;
        }

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, kit.Comp.FitTime, new WGFitMakerKitDoAfterEvent(), kit, user, kit)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                MultiplyDelay = false,
            }))
            return false;

        _audio.PlayPvs(kit.Comp.Sound, user);
        _ready.Tell(user, "wg-ipc-maker-start");
        return true;
    }

    private void OnFitted(Entity<WGIpcMakerKitComponent> ent, ref WGFitMakerKitDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || TerminatingOrDeleted(ent))
            return;

        args.Handled = true;
        if (!TryFit(args.User, ent.Comp.Maker))
            return;

        _audio.PlayPvs(ent.Comp.Sound, args.User);
        QueueDel(ent);
    }

    /// <summary>Puts a maker's limbs on a body at once, or says why not.</summary>
    public bool TryFit(EntityUid body, ProtoId<WGIpcMakerPrototype> id)
    {
        if (Refusal(body, id) is { } reason)
        {
            _ready.Tell(body, reason);
            return false;
        }

        var maker = _prototypes.Index(id);
        var pair = Pair(body, maker);
        foreach (var (part, _) in _body.GetBodyChildren(body))
        {
            if (!pair.ContainsValue(part))
                RemComp<WGIpcMakerPartComponent>(part);
        }

        foreach (var (layer, part) in pair)
        {
            Dress(body, part, layer, maker);
            var fitted = EnsureComp<WGIpcMakerPartComponent>(part);
            fitted.Maker = id;
            fitted.FittedAt = _timing.CurTime;
        }

        Refresh(body);
        _popup.PopupEntity(Loc.GetString("wg-ipc-maker-fitted", ("maker", Loc.GetString(maker.Name)), ("habit", Loc.GetString(maker.Description))),
            body, body, PopupType.Medium);
        return true;
    }

    /// <summary>Why a kit doesn't go on this body, or null.</summary>
    private LocId? Refusal(EntityUid body, ProtoId<WGIpcMakerPrototype> id)
    {
        if (!TryComp<HumanoidAppearanceComponent>(body, out var humanoid) || humanoid.BodyRig != null)
            return "wg-ipc-maker-refuse-custom";

        var maker = _prototypes.Index(id);
        if (maker.ChassisOnly && !_panel.IsSynthetic(body))
            return "wg-ipc-maker-refuse-chassis-only";

        var pair = Pair(body, maker);
        if (pair.Count < maker.Limbs.Count)
            return "wg-ipc-maker-refuse-missing";

        if (pair.Values.Any(part => !_traits.IsMechanical(part)))
            return "wg-ipc-maker-refuse-flesh";

        if (pair.Values.Any(part => !IsPlain(part)))
            return "wg-ipc-maker-refuse-hardware";

        if (pair.Values.All(part => CompOrNull<WGIpcMakerPartComponent>(part)?.Maker == id))
            return "wg-ipc-maker-refuse-same";

        return null;
    }

    /// <summary>The limbs a maker's kit is for that are on the body, by the layer each is drawn on.</summary>
    private Dictionary<HumanoidVisualLayers, EntityUid> Pair(EntityUid body, WGIpcMakerPrototype maker)
    {
        var pair = new Dictionary<HumanoidVisualLayers, EntityUid>();
        foreach (var (part, comp) in _body.GetBodyChildren(body))
        {
            if (comp.ToHumanoidLayers() is { } layer && maker.Limbs.ContainsKey(layer))
                pair.TryAdd(layer, part);
        }

        return pair;
    }

    /// <summary>Whether a limb is a machine's own kind, or a plain prosthetic, with no bought hardware for a kit to add to.</summary>
    private bool IsPlain(EntityUid part)
    {
        if (MetaData(part).EntityPrototype?.ID is not { } id
            || !PlainLimbs.Contains(id)
            && !MachineBodies.Any(body => _prototypes.Index(body).Slots.Values.Any(slot => slot.Part?.Id == id)))
            return false;

        var limb = Comp<BodyPartComponent>(part);
        foreach (var augment in _prototypes.EnumeratePrototypes<WGAugmentPrototype>())
        {
            if (augment.Autosurgeon is { } surgeonId
                && _prototypes.TryIndex(surgeonId, out var surgeonProto)
                && surgeonProto.TryComp<AutoSurgeonComponent>(out var surgeon, EntityManager.ComponentFactory)
                && surgeon.TargetOrgan == null
                && surgeon.TargetBodyPart == limb.PartType
                && surgeon.TargetBodyPartSymmetry == limb.Symmetry
                && _autoSurgeon.WgHasUpgrade(part, surgeon))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Gives one limb the maker's look. The limb carries it too, for when it comes off. Only this body changes: a saved
    /// character keeps what its owner picked.
    /// </summary>
    private void Dress(EntityUid body, EntityUid part, HumanoidVisualLayers layer, WGIpcMakerPrototype maker)
    {
        // An IPC's limbs are markings. Every other body has a drawn limb there, which a prosthetic's art takes the place of.
        var humanoid = Comp<HumanoidAppearanceComponent>(body);
        if (humanoid.MarkingSet.TryGetCategory(MarkingCategories.Chassis, out var chassis) && chassis.Count > 0)
            DressChassis((body, humanoid), part, layer, chassis, maker.Limbs[layer]);
        else
            DressLimb((body, humanoid), part, layer, maker.Style);
    }

    /// <summary>Draws the maker's limb over the body's own, cut to its shape, as an augment's style is.</summary>
    private void DressLimb(Entity<HumanoidAppearanceComponent> body, EntityUid part, HumanoidVisualLayers layer, ProtoId<WGAugmentStylePrototype> style)
    {
        var digitigrade = body.Comp.LegStyle is { } legStyle
                          && _prototypes.TryIndex(legStyle, out var legs)
                          && legs.Stance == LegStance.Digitigrade;
        if (WGAugmentRules.Look(_prototypes.Index(style), layer, digitigrade, body.Comp, _prototypes) is not { Id: { } sprite })
            return;

        // White, so a limb drawn in the skin colour before doesn't tint it.
        var look = new CustomBaseLayerInfo(sprite, Color.White);
        body.Comp.CustomBaseLayers[layer] = look;
        body.Comp.AugmentLayers[layer] = look;
        Dirty(body);

        var appearance = EnsureComp<BodyPartAppearanceComponent>(part);
        appearance.Type = layer;
        appearance.ID = sprite;
        appearance.Color = Color.White;
        Dirty(part, appearance);
    }

    /// <summary>Swaps an IPC's chassis marking on one layer for the maker's, in the colours it had.</summary>
    private void DressChassis(
        Entity<HumanoidAppearanceComponent> body,
        EntityUid part,
        HumanoidVisualLayers layer,
        IReadOnlyList<Marking> chassis,
        ProtoId<MarkingPrototype> marking)
    {
        var humanoid = body.Comp;
        var worn = -1;
        for (var i = 0; i < chassis.Count && worn < 0; i++)
        {
            if (_markings.Markings.TryGetValue(chassis[i].MarkingId, out var prototype) && prototype.BodyPart == layer)
                worn = i;
        }

        if (worn >= 0)
            _humanoid.SetMarkingId(body, MarkingCategories.Chassis, worn, marking.Id, humanoid);
        else
            _humanoid.AddMarking(body, marking.Id, humanoid.SkinColor, forced: true, humanoid: humanoid);

        if (!TryComp<BodyPartAppearanceComponent>(part, out var appearance))
            return;

        appearance.Markings[layer] = humanoid.MarkingSet.Markings.Values
            .SelectMany(list => list)
            .Where(m => _markings.Markings.TryGetValue(m.MarkingId, out var prototype) && prototype.BodyPart == layer)
            .Select(m => new Marking(m.MarkingId, m.MarkingColors.ToList()))
            .ToList();
        Dirty(part, appearance);
    }

    private void OnKitExamined(Entity<WGIpcMakerKitComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(_prototypes.Index(ent.Comp.Maker).Description));
    }

    private void OnPartExamined(Entity<WGIpcMakerPartComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-ipc-maker-part-examine", ("maker", Loc.GetString(_prototypes.Index(ent.Comp.Maker).Name))));
    }

    #endregion

    #region Which habit

    // Raised on the limb as it joins or leaves a body, and as it is switched on or off.
    private void OnPartModify(Entity<WGIpcMakerPartComponent> ent, ref BodyPartComponentsModifyEvent args)
    {
        if (!TerminatingOrDeleted(args.Body))
            Refresh(args.Body);
    }

    /// <summary>A limb takes its maker's look along when it comes off, so that another one in its place isn't drawn in it.</summary>
    private void OnPartRemoved(Entity<WGIpcHabitComponent> ent, ref BodyPartRemovedEvent args)
    {
        if (!TerminatingOrDeleted(ent)
            && HasComp<WGIpcMakerPartComponent>(args.Part)
            && TryComp<BodyPartAppearanceComponent>(args.Part, out var appearance)
            && TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            _humanoid.WgForgetPartLook((ent, humanoid), appearance.Type, appearance.ID);
    }

    /// <summary>Works out which habit the limbs on a body give, and switches to it.</summary>
    public void Refresh(EntityUid body)
    {
        if (TryComp<WGIpcHabitComponent>(body, out var habit))
            SetHabit((body, habit), FindHabit(body));
    }

    /// <summary>
    /// The habit a body has, or would have once <paramref name="refitted"/>, with what hangs from it, is back on and
    /// working. An arm always comes off without its hand, which can only follow it, so that hand isn't waited for.
    /// </summary>
    private WGIpcHabit FindHabit(EntityUid body, EntityUid? refitted = null)
    {
        var limbs = new List<(HumanoidVisualLayers Layer, WGIpcMakerPartComponent Kit)>();
        var back = refitted is { } loose ? _body.GetBodyPartChildren(loose).ToList() : new();
        var backIds = back.Select(child => child.Id).ToHashSet();
        var worn = new HashSet<HumanoidVisualLayers>();
        foreach (var (part, comp) in _body.GetBodyChildren(body).Where(child => !backIds.Contains(child.Id)).Concat(back))
        {
            if (comp.ToHumanoidLayers() is not { } layer)
                continue;

            worn.Add(layer);
            if ((comp.Enabled || backIds.Contains(part))
                && TryComp<WGIpcMakerPartComponent>(part, out var kit) && IsPlain(part))
                limbs.Add((layer, kit));
        }

        var follows = refitted is { } arm && HandLayer(Comp<BodyPartComponent>(arm)) is { } hand && !worn.Contains(hand)
            ? hand
            : (HumanoidVisualLayers?) null;

        // One maker at a time, and only with its whole pair.
        foreach (var maker in limbs.OrderByDescending(limb => limb.Kit.FittedAt).Select(limb => limb.Kit.Maker).Distinct())
        {
            var prototype = _prototypes.Index(maker);
            if (prototype.ChassisOnly && !_panel.IsSynthetic(body))
                continue;

            if (prototype.Limbs.Keys.All(layer => layer == follows || limbs.Any(limb => limb.Layer == layer && limb.Kit.Maker == maker)))
                return prototype.Habit;
        }

        return WGIpcHabit.None;
    }

    /// <summary>The layer of the hand that goes on this part, if it is an arm.</summary>
    private static HumanoidVisualLayers? HandLayer(BodyPartComponent part)
    {
        return (part.PartType, part.Symmetry) switch
        {
            (BodyPartType.Arm, BodyPartSymmetry.Left) => HumanoidVisualLayers.LHand,
            (BodyPartType.Arm, BodyPartSymmetry.Right) => HumanoidVisualLayers.RHand,
            _ => null,
        };
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        _active.Clear();
        var query = EntityQueryEnumerator<WGIpcHabitComponent>();
        while (query.MoveNext(out var uid, out var habit))
        {
            if (habit.Active != WGIpcHabit.None)
                _active.Add((uid, habit));
        }

        foreach (var ent in _active)
        {
            // An autosurgeon can put hardware in a fitted limb, which tells nobody.
            Refresh(ent);
            Upkeep(ent, (float) Interval.TotalSeconds);
        }
    }
}
