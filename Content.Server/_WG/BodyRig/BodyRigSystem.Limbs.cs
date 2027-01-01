using System.Linq;
using System.Numerics;
using Content.Server._Mono.Body.Systems;
using Content.Server._WG.Wolfmed.Damage;
using Content.Server._WG.Wolfmed.Gore;
using Content.Server.Polymorph.Components;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.GearMounts;
using Content.Shared._WG.LimbTargeting;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared._White.Standing;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Cloning;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Movement.Components;
using Content.Shared.Humanoid;
using Content.Shared.Movement.Systems;
using Content.Shared.Rejuvenate;
using Content.Shared.Standing;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.BodyRig;

// Gameplay follows the body: its arm, hand, leg, foot, tail and segment parts become that many limbs, so four hand
// parts are four hands and a body with no feet has no shoes. Each hangs from what it is drawn on and is lost with it.
// The torso and head always stay, as the organs live there. A limb given an ability its kind lacks (a tail that holds
// items, an arm the body walks on) gets it here, and loses it while the limb is off or disabled.
public sealed partial class BodyRigSystem
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private WGGearMountSystem _mounts = default!;
    [Dependency] private BodyRigPoseSystem _poses = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WolfmedWoundTraitSystem _traits = default!;
    [Dependency] private WolfmedGoreSystem _gore = default!;
    [Dependency] private SharedWolfmedConsciousnessSystem _consciousness = default!;

    /// <summary>The limbs a species lacking one of its own is given.</summary>
    private static Dictionary<(BodyPartType Type, BodyPartSymmetry Side), EntProtoId> HumanLimbs => BodyRigShapeSystem.HumanLimbs;

    /// <summary>The same for a body whose torso is a chassis.</summary>
    private static readonly Dictionary<(BodyPartType, BodyPartSymmetry), EntProtoId> SyntheticLimbs = new()
    {
        [(BodyPartType.Arm, BodyPartSymmetry.Left)] = "LeftArmIPC",
        [(BodyPartType.Arm, BodyPartSymmetry.Right)] = "RightArmIPC",
        [(BodyPartType.Hand, BodyPartSymmetry.Left)] = "LeftHandIPC",
        [(BodyPartType.Hand, BodyPartSymmetry.Right)] = "RightHandIPC",
        [(BodyPartType.Leg, BodyPartSymmetry.Left)] = "LeftLegIPC",
        [(BodyPartType.Leg, BodyPartSymmetry.Right)] = "RightLegIPC",
        [(BodyPartType.Foot, BodyPartSymmetry.Left)] = "LeftFootIPC",
        [(BodyPartType.Foot, BodyPartSymmetry.Right)] = "RightFootIPC",
        [(BodyPartType.Tail, BodyPartSymmetry.None)] = "WGBodyRigTailIPC",
        [(BodyPartType.Segment, BodyPartSymmetry.None)] = "WGBodyRigSegmentIPC",
    };

    /// <summary>Damage of a group on one part at which its wounds show at each tier.</summary>
    private static readonly FixedPoint2[] WoundTiers = { 10, 35, 70 };

    private static readonly TimeSpan WoundUpdate = TimeSpan.FromSeconds(1);

    private void InitializeLimbs()
    {
        InitializeReattach();
        SubscribeLocalEvent<BodyRigLimbsComponent, CloningEvent>(OnCloned);
        // Before the items are handed over, so the copy has the hands and mounts for them.
        SubscribeLocalEvent<PolymorphedEntityComponent, ComponentStartup>(OnPolymorphing);
        SubscribeLocalEvent<BodyRigLimbsComponent, BodyPartRemovedEvent>(OnPartRemoved);
        SubscribeLocalEvent<BodyRigLimbsComponent, BodyPartAddedEvent>(OnPartAdded);
        SubscribeLocalEvent<BodyRigLimbsComponent, WolfmedDetachAttemptEvent>(OnDetachAttempt);
        SubscribeLocalEvent<BodyRigLimbsComponent, RejuvenateEvent>(OnRejuvenate, after: new[] { typeof(BodyRejuvenateSystem) });
        SubscribeLocalEvent<BodyRigGrantedPartComponent, BodyPartComponentsModifyEvent>(OnPartToggled);
        SubscribeLocalEvent<BodyRigLimbsComponent, BodyRigOneLegEvent>(OnOneLeg);
    }

    private void OnCloned(Entity<BodyRigLimbsComponent> ent, ref CloningEvent args)
    {
        FitCopy(ent, args.Target);
    }

    private void OnPolymorphing(Entity<PolymorphedEntityComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.Configuration is { TransferHumanoidAppearance: true }
            && TryComp<BodyRigLimbsComponent>(ent.Comp.Parent, out var limbs))
            FitCopy((ent.Comp.Parent, limbs), ent);
    }

    /// <summary>Fits the limbs of a body that is given a copy of another's appearance to the custom body in it.</summary>
    private void FitCopy(Entity<BodyRigLimbsComponent> from, EntityUid copy)
    {
        if (from.Comp.Body is { } rig
            && HasComp<HumanoidAppearanceComponent>(copy)
            && TryComp<HumanoidAppearanceComponent>(from, out var humanoid)
            && humanoid.BodyRig == from.Comp.Hash)
            FitLimbs(copy, from.Comp.Hash, rig);
    }

    /// <summary>
    /// Takes back all a custom body gave its wearer but the limbs: abilities, names, sockets, mounts and poses.
    /// </summary>
    private void GiveUpBody(EntityUid uid)
    {
        if (TryComp<BodyRigLimbsComponent>(uid, out var limbs))
        {
            var fallen = TryComp<BodyComponent>(uid, out var body) && body.LegEntities.Count == 0 && body.RequiredLegs > 0;

            // Only legs carry it from now on. A body that has none, and went on a tail, must not fall for good.
            if (limbs.Body is { } rig && body != null)
                _body.WgSetRequiredLegs((uid, body), rig.Parts.Count(p => (BodyRigRules.Innate(p.Kind) & BodyRigAbility.Moves) != 0));

            foreach (var part in limbs.Granted.Keys)
            {
                Revoke((uid, limbs), part);
            }

            // One that was lost and put on another body is that one's.
            foreach (var part in limbs.Parts.Keys.Where(part => !TerminatingOrDeleted(part) && (CompOrNull<BodyPartComponent>(part)?.Body ?? uid) == uid))
            {
                RemComp<BodyRigGrantedPartComponent>(part);
                RemComp<WGLimbComponent>(part);
                RemComp<BodyRigWearsComponent>(part);
                SetToughness(part, 1f);
                Rename(part, null);
            }

            // The head of a body that draws none has them too, though it stands for no part.
            foreach (var (part, _) in _body.GetBodyChildren(uid, body))
            {
                RemComp<BodyRigSocketsComponent>(part);
                RemComp<BodyRigWearsComponent>(part);
            }

            if (body != null && !TerminatingOrDeleted(uid))
                StandUnfitted((uid, body), limbs, fallen);
        }

        if (!TerminatingOrDeleted(uid))
            _sizes.Fit(uid, null);
        RemComp<BodyRigLimbsComponent>(uid);
        RemComp<BodyRigWoundsComponent>(uid);
        RemComp<WGLimbPlacesComponent>(uid);
        _mounts.SetMounts(uid, new List<WGGearMount>());
        _poses.SetPoses(uid, null);
        if (TerminatingOrDeleted(uid))
            return;

        var ev = new BodyRigPresentEvent();
        RaiseLocalEvent(uid, ref ev);
    }

    /// <summary>How a body moves once only its legs carry it. With none that it needs, it neither crawls nor lies there.</summary>
    private void StandUnfitted(Entity<BodyComponent> body, BodyRigLimbsComponent limbs, bool fallen)
    {
        if (body.Comp.RequiredLegs > 0)
        {
            _body.UpdateMovementSpeed(body, body.Comp);
            return;
        }

        var speed = Speed(limbs);
        _movement.ChangeBaseSpeed(body, speed.WalkSpeed, speed.SprintSpeed, speed.Acceleration);
        _movement.RefreshMovementSpeedModifiers(body);
        if (fallen)
            _standing.Stand(body, force: !HasComp<LayingDownComponent>(body));
    }

    /// <summary>Adds and takes away limbs until the body has one for each of the custom body's limb parts.</summary>
    public void FitLimbs(EntityUid uid, string hash, BodyRigData rig)
    {
        if (!TryComp<BodyComponent>(uid, out var body) || body.RootContainer.ContainedEntity is not { } torso)
            return;

        var held = Held(uid);

        // Read before the legs may go, and kept, so a body later refitted to other legs still moves at its species' speed.
        var speed = LegSpeed((uid, body));
        _poses.SetPoses(uid, rig, HasComp<BodyRigRaisedComponent>(uid));
        var limbs = EnsureComp<BodyRigLimbsComponent>(uid);
        limbs.Speed ??= speed;

        // Nothing is required while limbs come and go, so swapping legs for a tail doesn't knock the body down.
        _body.WgSetRequiredLegs((uid, body), 0);
        foreach (var part in limbs.Granted.Keys)
        {
            Revoke((uid, limbs), part);
        }

        limbs.Granted.Clear();
        var again = limbs.Hash == hash;
        limbs.Hash = hash;
        limbs.Body = rig;
        limbs.Parts.Clear();
        limbs.Shows.Clear();
        limbs.Places.Clear();
        limbs.Fitted = false;
        limbs.Mounts.Clear();

        // The torso and head stand for the custom body's own. With no head part the head is hidden in the torso: it takes
        // a share of the torso's hits, and they show there.
        var torsoPart = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso);
        var headPart = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Head);
        limbs.Parts[torso] = torsoPart;
        limbs.Shows[torsoPart] = torso;
        limbs.Core = BodyRigRules.Chain(rig, torsoPart);
        limbs.Stays = 0;
        if (headPart >= 0
            && _body.GetBodyChildrenOfType(uid, BodyPartType.Head, body).FirstOrDefault().Id is { Valid: true } head)
        {
            limbs.Parts[head] = headPart;
            limbs.Shows[headPart] = head;
            limbs.Core |= BodyRigRules.Chain(rig, headPart) & ~(1UL << headPart);
        }

        for (var i = 0; i < rig.Parts.Count; i++)
        {
            if (BodyRigRules.CarriesCore(rig.Parts[i]))
                limbs.Stays |= limbs.Core & 1UL << i;
        }

        FitParts(uid, torso, rig, limbs, again);

        foreach (var (entity, index) in limbs.Parts)
        {
            GiveAbilities((uid, limbs), entity, index, rig);
            Grant((uid, limbs), entity);
        }

        Hold(uid, held);

        // Every part that carries the body counts; losing them all must not knock down a body that never had any.
        var movers = BodyRigRules.Count(rig, BodyRigAbility.Moves);
        _body.WgSetRequiredLegs((uid, body), movers);
        _body.UpdateMovementSpeed(uid, body);
        // The parts were swapped quietly, so consciousness learns now what carries the body, and that it stood on it.
        _consciousness.Refresh(uid);

        // Nothing it stands on can be shot from under it, and it pays for that in speed.
        if (movers == 0 && limbs.Speed is { } own)
        {
            var share = Math.Clamp(_cfg.GetCVar(BodyRigCVars.LeglessSpeed), 0f, 1f);
            _movement.ChangeBaseSpeed(uid, own.Walk * share, own.Sprint * share, own.Acceleration);
            _movement.RefreshMovementSpeedModifiers(uid);
        }

        // What aiming at a zone with several limbs goes by, and what examining and the health analyzer call them.
        foreach (var (entity, index) in limbs.Parts)
        {
            Describe(entity, index, rig);
        }

        NotePlaces((uid, limbs));

        if (TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) && humanoid.BodyRigPresent != ulong.MaxValue)
        {
            humanoid.BodyRigPresent = ulong.MaxValue;
            Dirty(uid, humanoid);
        }

        foreach (var mount in _mounts.MountsOf(rig))
        {
            limbs.Mounts.Add((mount, BodyRigRules.Chain(rig, mount.Part)));
        }

        _mounts.SetMounts(uid, limbs.Mounts.Select(m => m.Mount).ToList());

        var wounds = EnsureComp<BodyRigWoundsComponent>(uid);
        wounds.Tiers = new List<byte>(new byte[rig.Parts.Count * 2]);
        Dirty(uid, wounds);
        FitShape((uid, limbs), rig);
        var ev = new BodyRigPresentEvent();
        RaiseLocalEvent(uid, ref ev);
    }

    /// <summary>What a body holds, and on which side.</summary>
    private List<(EntityUid Item, HandLocation Side)> Held(EntityUid uid)
    {
        return _hands.EnumerateHands(uid)
            .Where(hand => hand.HeldEntity is { } item && !HasComp<VirtualItemComponent>(item))
            .Select(hand => (hand.HeldEntity!.Value, hand.Location))
            .ToList();
    }

    /// <summary>Gives back what was dropped from hands that were made anew, on the same side where there is one free.</summary>
    private void Hold(EntityUid uid, List<(EntityUid Item, HandLocation Side)> held)
    {
        foreach (var (item, side) in held)
        {
            if (TerminatingOrDeleted(item) || _hands.IsHolding(uid, item, out _))
                continue;

            var hand = _hands.EnumerateHands(uid)
                .Where(hand => hand.HeldEntity == null)
                .OrderBy(hand => hand.Location != side)
                .FirstOrDefault();
            if (hand != null)
                _hands.TryPickup(uid, item, hand, checkActionBlocker: false, animate: false);
        }
    }

    /// <summary>Records the abilities the custom body gives a limb beyond its kind's.</summary>
    private void GiveAbilities(Entity<BodyRigLimbsComponent> ent, EntityUid limb, int index, BodyRigData rig)
    {
        // A wing does nothing by itself; the flight muscles look for it.
        var given = rig.Parts[index].Abilities & ~BodyRigRules.Innate(rig.Parts[index].Kind) & ~BodyRigAbility.Wing;
        if (given == BodyRigAbility.None)
            return;

        ent.Comp.Granted[limb] = new BodyRigGrant(given, rig.Parts[index].Side);
        EnsureComp<BodyRigGrantedPartComponent>(limb);
    }

    /// <summary>Gives a limb the place among others of its zone, the size and the name of the part it stands for.</summary>
    private void Describe(EntityUid entity, int index, BodyRigData rig)
    {
        var limb = EnsureComp<WGLimbComponent>(entity);
        limb.Order = index;
        limb.Size = Math.Max(1, BodyRigSize.Area(rig.Parts[index]));
        Toughen(entity, limb, rig, index);
        Dirty(entity, limb);
        if (rig.Parts[index].Kind is not (BodyRigKind.Torso or BodyRigKind.Head))
            Rename(entity, rig.Parts[index].Name);
    }

    /// <summary>Names a limb as its custom body does, without what would be markup; or as its prototype does.</summary>
    private void Rename(EntityUid limb, string? name)
    {
        name = name?.Replace("[", "").Replace("]", "").Trim();
        if (string.IsNullOrEmpty(name))
            name = MetaData(limb).EntityPrototype?.Name ?? MetaData(limb).EntityName;

        _meta.SetEntityName(limb, name);
    }

    /// <summary>
    /// Makes the body's limbs match the custom body's, kind by kind and side by side, and hangs each from what it is
    /// drawn on.
    /// </summary>
    /// <param name="again">Whether the body is fitted to the same custom body as before, so that its limbs keep their parts.</param>
    private void FitParts(EntityUid uid, EntityUid torso, BodyRigData rig, BodyRigLimbsComponent limbs, bool again)
    {
        var defaults = _traits.IsChassis(torso) ? SyntheticLimbs : HumanLimbs;

        // Its own limbs rather than the ones it has now: cyberware in one must not be copied to the others.
        var templates = NaturalLimbs((uid, Comp<BodyComponent>(uid)));

        foreach (var (type, side) in HumanLimbs.Keys)
        {
            foreach (var surplus in Limbs(uid, type, side).Skip(BodyRigRules.Limbs(rig, type, side).Count).ToList())
            {
                RemoveQuietly(surplus);
            }
        }

        var order = new List<(int Part, BodyPartType Type, BodyPartSymmetry Side)>();
        foreach (var (type, side) in HumanLimbs.Keys)
        {
            var want = BodyRigRules.Limbs(rig, type, side);
            var have = Limbs(uid, type, side);
            order.AddRange(want.Select(part => (part, type, side)));
            foreach (var (part, limb) in Pair(want, have, again))
            {
                limbs.Parts[limb] = part;
                limbs.Shows[part] = limb;
            }
        }

        // What a limb hangs from goes first. OrderBy keeps the order between equals.
        foreach (var (part, type, side) in order.OrderBy(limb => BitOperations.PopCount(BodyRigRules.Chain(rig, limb.Part))))
        {
            // A hand made anew took what hung from it along.
            if (limbs.Shows.TryGetValue(part, out var limb) && TerminatingOrDeleted(limb))
            {
                limbs.Parts.Remove(limb);
                limbs.Shows.Remove(part);
            }

            if (limbs.Shows.TryGetValue(part, out limb))
            {
                var parent = ParentOf(uid, torso, rig, limbs, part, type, side, limb);
                if (_body.GetParentPartOrNull(limb) == parent)
                    continue;

                // A hand is known by the slot it is in, so one that changes slots is made anew.
                if (type != BodyPartType.Hand)
                {
                    if (!_body.WgMovePart(limb, parent, FreeSlot(uid, Comp<BodyPartComponent>(limb))))
                        Log.Error($"Could not move {ToPrettyString(limb)} of {ToPrettyString(uid)} for its custom body");

                    continue;
                }

                limbs.Parts.Remove(limb);
                limbs.Shows.Remove(part);
                RemoveQuietly(limb);
            }

            var added = SpawnAttachedTo(templates.GetValueOrDefault((type, side), defaults[(type, side)]), Transform(uid).Coordinates);
            var comp = Comp<BodyPartComponent>(added);
            comp.Symmetry = side;
            // A tail or segment of a body without bones, such as a slime's, has none either.
            if (type is BodyPartType.Tail or BodyPartType.Segment
                && CompOrNull<WolfmedBodyPartComponent>(torso)?.FractureProfile == null
                && TryComp<WolfmedBodyPartComponent>(added, out var bones))
            {
                bones.FractureProfile = null;
            }

            var carrier = ParentOf(uid, torso, rig, limbs, part, type, side, null);
            if (!_body.TryCreatePartSlotAndAttach(carrier, FreeSlot(uid, comp), added, type))
            {
                Log.Error($"Could not attach a {type} to {ToPrettyString(uid)} for its custom body");
                Del(added);
                continue;
            }

            limbs.Parts[added] = part;
            limbs.Shows[part] = added;
        }
    }

    /// <summary>
    /// Which limb stands for which part. One of the same custom body stays what it was, however many before it are lost;
    /// the others take the parts that are left, in order.
    /// </summary>
    private List<(int Part, EntityUid Limb)> Pair(List<int> parts, List<EntityUid> limbs, bool again)
    {
        var pairs = new List<(int Part, EntityUid Limb)>();
        if (again)
        {
            foreach (var part in parts)
            {
                var own = limbs.FindIndex(limb => CompOrNull<WGLimbComponent>(limb)?.Order == part);
                if (own >= 0)
                    pairs.Add((part, limbs[own]));
            }
        }

        var left = limbs.Except(pairs.Select(pair => pair.Limb)).ToList();
        pairs.AddRange(parts.Except(pairs.Select(pair => pair.Part)).Zip(left));
        return pairs;
    }

    /// <summary>The body's limbs of a type and side, in the order of the parts they last stood for.</summary>
    private List<EntityUid> Limbs(EntityUid uid, BodyPartType type, BodyPartSymmetry side)
    {
        return _body.GetBodyChildrenOfType(uid, type, symmetry: side)
            .Select(limb => limb.Id)
            .OrderBy(limb => CompOrNull<WGLimbComponent>(limb)?.Order ?? int.MaxValue)
            .ToList();
    }

    /// <summary>
    /// What a limb hangs from: the nearest part it is drawn on that is a body part, else the torso. A hand or foot
    /// drawn on the torso goes on an arm or leg of its side that has none, if there is one.
    /// </summary>
    private EntityUid ParentOf(
        EntityUid uid,
        EntityUid torso,
        BodyRigData rig,
        BodyRigLimbsComponent limbs,
        int part,
        BodyPartType type,
        BodyPartSymmetry side,
        EntityUid? limb)
    {
        for (var on = rig.Parts[part].Parent; on >= 0; on = rig.Parts[on].Parent)
        {
            if (!limbs.Shows.TryGetValue(on, out var shown))
                continue;

            if (shown != torso)
                return shown;

            break;
        }

        BodyPartType? carrier = type switch
        {
            BodyPartType.Hand => BodyPartType.Arm,
            BodyPartType.Foot => BodyPartType.Leg,
            _ => null,
        };

        if (carrier is not { } carrierType)
            return torso;

        // Not on one that ends up on a hand or foot, which may be this one or be on what is on it.
        var ends = 0UL;
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            if (rig.Parts[i].Kind is BodyRigKind.Hand or BodyRigKind.Foot)
                ends |= 1UL << i;
        }

        var under = limb is { } moved ? _body.GetBodyPartChildren(moved).Select(c => c.Id).ToHashSet() : new HashSet<EntityUid>();
        var carriers = _body.GetBodyChildrenOfType(uid, carrierType, symmetry: side)
            .Select(c => c.Id)
            .Where(c => !under.Contains(c)
                        && limbs.Parts.TryGetValue(c, out var index)
                        && (BodyRigRules.Chain(rig, index) & ends) == 0)
            .ToList();
        var current = limb is { } existing ? _body.GetParentPartOrNull(existing) : null;
        if (current is { } own && (own == torso || carriers.Contains(own)))
            return own;

        var carrying = _body.GetBodyChildrenOfType(uid, type, symmetry: side).Select(l => _body.GetParentPartOrNull(l.Id)).ToHashSet();
        return carriers.FirstOrDefault(c => !carrying.Contains(c), torso);
    }

    /// <summary>
    /// A slot for a limb that no other part of the body is in. A part joins the body only in a slot named after it
    /// ("left arm"), and a hand is named after its slot, so further limbs of a side are numbered.
    /// </summary>
    private string FreeSlot(EntityUid uid, BodyPartComponent limb)
    {
        var used = _body.GetBodyChildren(uid).Select(part => _body.GetParentPartAndSlotOrNull(part.Id)?.Slot).ToHashSet();
        var name = _body.GetSlotFromBodyPart(limb);
        var slot = name;
        for (var n = 1; used.Contains(slot); n++)
        {
            slot = $"{name} {n}";
        }

        return slot;
    }

    /// <summary>Deletes a limb and what hangs from it without the losses an amputation would charge.</summary>
    private void RemoveQuietly(EntityUid part)
    {
        // From the ends inwards, so that each leaves the body by itself: legs deleted along with what they hang from
        // would still count as carrying the body.
        foreach (var (child, comp) in _body.GetBodyPartChildren(part).Reverse().ToList())
        {
            comp.IsVital = false;
            Del(child);
        }
    }

    /// <summary>A segment the torso or head is drawn on stays, and so does a head that isn't drawn.</summary>
    private void OnDetachAttempt(Entity<BodyRigLimbsComponent> ent, ref WolfmedDetachAttemptEvent args)
    {
        if (ent.Comp.Parts.TryGetValue(args.Part, out var part) && (ent.Comp.Stays & 1UL << part) != 0
            || _targets.IsHidden(ent, args.Part))
        {
            args.Cancelled = true;
        }
    }

    /// <summary>
    /// Whether rejuvenation puts back a part the species has. A custom body's limbs are fitted again instead: the
    /// species' arm would share its hand's slot with that of an arm on a segment, and take the hand when it goes.
    /// </summary>
    public bool Restores(EntityUid uid, EntProtoId part)
    {
        return !IsFitted(uid) || PartOf(part)?.PartType is BodyPartType.Torso or BodyPartType.Head;
    }

    /// <summary>Rejuvenation leaves the limbs to the custom body, which is fitted again if any are missing.</summary>
    private void OnRejuvenate(Entity<BodyRigLimbsComponent> ent, ref RejuvenateEvent args)
    {
        if (ent.Comp.Body is { } rig && !IsWhole(ent, rig))
            FitLimbs(ent, ent.Comp.Hash, rig);
    }

    /// <summary>Whether a fitted body has all its limbs, and no others.</summary>
    private bool IsWhole(Entity<BodyRigLimbsComponent> ent, BodyRigData rig)
    {
        // A body that draws no head still has one.
        var heads = BodyRigRules.Count(rig, BodyRigKind.Head) > 0;
        var limbs = _body.GetBodyChildren(ent)
            .Where(part => heads || part.Component.PartType != BodyPartType.Head)
            .Select(part => part.Id)
            .ToHashSet();
        return ent.Comp.Shows.Count > ent.Comp.Places.Count && limbs.SetEquals(ent.Comp.Shows.Values);
    }

    private void OnPartRemoved(Entity<BodyRigLimbsComponent> ent, ref BodyPartRemovedEvent args)
    {
        if (_swapping)
            return;
        Sever(ent, args.Part);
        SetPresent(ent, args.Part.Owner, false);
        Revoke(ent, args.Part.Owner);
        RemComp<BodyRigSocketsComponent>(args.Part);
        UpdateSockets(ent);
    }

    private void OnPartAdded(Entity<BodyRigLimbsComponent> ent, ref BodyPartAddedEvent args)
    {
        if (_swapping)
            return;
        RemComp<BodyRigSeveredComponent>(args.Part);
        Adopt(ent, args.Part);

        // One that is no part of this body must not answer to the number it had on another.
        if (ent.Comp.Fitted
            && !(ent.Comp.Parts.TryGetValue(args.Part, out var index) && ent.Comp.Shows.GetValueOrDefault(index) == args.Part.Owner))
        {
            RemComp<WGLimbComponent>(args.Part);
        }

        SetPresent(ent, args.Part.Owner, true);
        if (args.Part.Comp.Enabled)
            Grant(ent, args.Part.Owner);

        UpdateSockets(ent);
    }

    /// <summary>A part switched on or off. Of the events for it, the one raised for every type and once it is done.</summary>
    private void OnPartToggled(Entity<BodyRigGrantedPartComponent> ent, ref BodyPartComponentsModifyEvent args)
    {
        if (!TryComp<BodyRigLimbsComponent>(args.Body, out var limbs))
            return;

        if (args.Add)
            Grant((args.Body, limbs), ent);
        else
            Revoke((args.Body, limbs), ent);
    }

    /// <summary>Gives a limb the abilities the custom body gave it beyond its kind's, if it has any.</summary>
    private void Grant(Entity<BodyRigLimbsComponent> ent, EntityUid part)
    {
        if (!ent.Comp.Granted.TryGetValue(part, out var grant)
            || grant.Active
            || TerminatingOrDeleted(ent)
            || !TryComp<BodyPartComponent>(part, out var partComp)
            || !partComp.Enabled
            || partComp.Body != ent.Owner)
        {
            return;
        }

        grant.Active = true;
        if ((grant.Abilities & BodyRigAbility.Holds) != 0)
        {
            // Named after the limb's slot like every hand, so it is unique and reads as where it is.
            grant.Hand = SharedBodySystem.GetPartSlotContainerId(partComp.ParentSlot?.Id ?? MetaData(part).EntityName);
            var location = grant.Side switch
            {
                BodyRigSide.Left => HandLocation.Left,
                BodyRigSide.Right => HandLocation.Right,
                _ => HandLocation.Middle,
            };

            _hands.AddHand(ent, grant.Hand, location);
        }

        if ((grant.Abilities & BodyRigAbility.Moves) != 0 && TryComp<BodyComponent>(ent, out var body))
        {
            if (!HasComp<MovementBodyPartComponent>(part))
                AddComp(part, Speed(ent.Comp));

            _body.WgAddMover((ent, body), part);
        }
    }

    /// <summary>Takes back what <see cref="Grant"/> gave a limb, keeping the record so it is given again on return.</summary>
    private void Revoke(Entity<BodyRigLimbsComponent> ent, EntityUid part)
    {
        if (!ent.Comp.Granted.TryGetValue(part, out var grant) || !grant.Active)
            return;

        grant.Active = false;
        if (TerminatingOrDeleted(ent))
            return;

        if (grant.Hand is { } hand)
        {
            _hands.RemoveHand(ent, hand);
            grant.Hand = null;
        }

        if ((grant.Abilities & BodyRigAbility.Moves) != 0 && TryComp<BodyComponent>(ent, out var body))
            _body.WgRemoveMover((ent, body), part);
    }

    /// <summary>What a limb that carries the body without being a leg moves it at.</summary>
    private static MovementBodyPartComponent Speed(BodyRigLimbsComponent limbs)
    {
        var speed = new MovementBodyPartComponent();
        if (limbs.Speed is { } own)
            (speed.WalkSpeed, speed.SprintSpeed, speed.Acceleration) = own;

        return speed;
    }

    /// <summary>What goes on a single leg gains half of what a better one gives, as if its other were its species'.</summary>
    private void OnOneLeg(Entity<BodyRigLimbsComponent> ent, ref BodyRigOneLegEvent args)
    {
        if (ent.Comp.Speed is not { } own)
            return;

        args.Walk = Math.Min(args.Walk, (args.Walk + own.Walk) / 2);
        args.Sprint = Math.Min(args.Sprint, (args.Sprint + own.Sprint) / 2);
        args.Acceleration = Math.Min(args.Acceleration, (args.Acceleration + own.Acceleration) / 2);
    }

    /// <summary>Has a limb that comes off show its own art. The limbs on it come off by themselves, and show theirs.</summary>
    private void Sever(Entity<BodyRigLimbsComponent> ent, EntityUid limb)
    {
        if (!ent.Comp.Parts.TryGetValue(limb, out var index)
            || ent.Comp.Body is not { } rig
            || TerminatingOrDeleted(limb)
            || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid)
            || humanoid.BodyRig != ent.Comp.Hash)
        {
            return;
        }

        // With it goes what is drawn on it and isn't a limb.
        var lost = ent.Comp.Places.Keys.Aggregate(ent.Comp.Core, (mask, part) => mask | 1UL << part);
        var present = 0UL;
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            if (BodyRigLoops.IsUnder(rig, i, index)
                && (BodyRigRules.Chain(rig, i) & ~BodyRigRules.Chain(rig, index) & lost) == 0)
            {
                present |= 1UL << i;
            }
        }

        var severed = EnsureComp<BodyRigSeveredComponent>(limb);
        severed.Hash = ent.Comp.Hash;
        severed.Part = index;
        severed.Present = present;
        severed.Skin = humanoid.SkinColor;
        severed.Eyes = humanoid.EyeColor;
        Dirty(limb, severed);
    }

    /// <summary>The speeds of the body's first leg, if it has one.</summary>
    private (float Walk, float Sprint, float Acceleration)? LegSpeed(Entity<BodyComponent> body)
    {
        foreach (var (leg, _) in _body.GetBodyChildrenOfType(body, BodyPartType.Leg, body.Comp))
        {
            if (TryComp<MovementBodyPartComponent>(leg, out var speed))
                return (speed.WalkSpeed, speed.SprintSpeed, speed.Acceleration);
        }

        return null;
    }

    /// <summary>A limb of the custom body lost or put back: that part, and what hangs from it, shows or not.</summary>
    private void SetPresent(Entity<BodyRigLimbsComponent> ent, EntityUid part, bool present)
    {
        // Limbs that move while the body is fitted must not cost it its mounts; the fit shows them all at its end.
        if (!ent.Comp.Fitted
            || !ent.Comp.Parts.TryGetValue(part, out var index)
            || TerminatingOrDeleted(ent)
            || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return;

        var bit = 1UL << index;
        var mask = (present ? humanoid.BodyRigPresent | bit : humanoid.BodyRigPresent & ~bit) | ent.Comp.Core;
        if (mask == humanoid.BodyRigPresent)
            return;

        humanoid.BodyRigPresent = mask;
        Dirty(ent, humanoid);
        // A mount goes with its part, and with anything that part hangs from.
        _mounts.SetMounts(ent, ent.Comp.Mounts.Where(m => (mask & m.Chain) == m.Chain).Select(m => m.Mount).ToList());
        var ev = new BodyRigPresentEvent();
        RaiseLocalEvent(ent, ref ev);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<BodyRigLimbsComponent, BodyRigWoundsComponent>();
        while (query.MoveNext(out var uid, out var limbs, out var wounds))
        {
            if (now < limbs.NextWoundUpdate)
                continue;

            limbs.NextWoundUpdate = now + WoundUpdate;
            var blood = _gore.GetBloodColor(uid) ?? WolfmedWoundOverlaySystem.FallbackBlood;
            var changed = wounds.Blood != blood;
            wounds.Blood = blood;
            var headless = limbs.Body is { } rig && BodyRigRules.Count(rig, BodyRigKind.Head) == 0;
            for (var i = 0; i * 2 + 1 < wounds.Tiers.Count; i++)
            {
                byte brute = 0, burn = 0;
                if (limbs.Shows.TryGetValue(i, out var part) && TryComp<DamageableComponent>(part, out var damage))
                {
                    brute = Tier(damage.DamagePerGroup.GetValueOrDefault("Brute"));
                    burn = Tier(damage.DamagePerGroup.GetValueOrDefault("Burn"));
                }

                if (headless && limbs.Body!.Parts[i].Kind == BodyRigKind.Torso)
                {
                    foreach (var (head, _) in _body.GetBodyChildrenOfType(uid, BodyPartType.Head))
                    {
                        if (!TryComp(head, out damage))
                            continue;

                        brute = Math.Max(brute, Tier(damage.DamagePerGroup.GetValueOrDefault("Brute")));
                        burn = Math.Max(burn, Tier(damage.DamagePerGroup.GetValueOrDefault("Burn")));
                    }
                }

                if (wounds.Tiers[i * 2] == brute && wounds.Tiers[i * 2 + 1] == burn)
                    continue;

                wounds.Tiers[i * 2] = brute;
                wounds.Tiers[i * 2 + 1] = burn;
                changed = true;
            }

            if (changed)
                Dirty(uid, wounds);
        }
    }

    private static byte Tier(FixedPoint2 amount)
    {
        byte tier = 0;
        while (tier < WoundTiers.Length && amount >= WoundTiers[tier])
        {
            tier++;
        }

        return tier;
    }
}
