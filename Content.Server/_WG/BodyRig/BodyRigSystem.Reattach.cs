using System.Linq;
using Content.Server.Popups;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._Shitmed.BodyEffects.Subsystems;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared._WG.BodyRig;
using Content.Shared.Body.Part;

namespace Content.Server._WG.BodyRig;

// Putting limbs back on: each part of the body keeps the places of the limbs it has lost, the reattach surgery fills
// them, and whatever limb ends up in one stands for the part that was there.
public sealed partial class BodyRigSystem
{
    [Dependency] private BodyRigSurgerySystem _reattach = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private WoundDamageRoutingSystem _routing = default!;

    private void InitializeReattach()
    {
        SubscribeLocalEvent<BodyRigReattachStepComponent, SurgeryStepEvent>(OnReattachStep);
        SubscribeLocalEvent<BodyRigAffixStepComponent, SurgeryStepEvent>(OnAffixStep);
        SubscribeLocalEvent<BodyRigLimbsComponent, BodyRigAttachingEvent>(OnAttaching);
        SubscribeLocalEvent<BodyRigLimbsComponent, BodyRigAttachedEvent>(OnAttached);
    }

    /// <summary>The ordinary surgeries give a limb a hand or foot of its own only where the body lacks one, too.</summary>
    private void OnAttaching(Entity<BodyRigLimbsComponent> ent, ref BodyRigAttachingEvent args)
    {
        args.Stock ??= HoldStock(ent, args.Limb);
    }

    private void OnAttached(Entity<BodyRigLimbsComponent> ent, ref BodyRigAttachedEvent args)
    {
        if (args.Attached)
            GiveStock(args.Limb, args.Stock);
        else
            args.Stock.Active = false;
    }

    /// <summary>Notes where each limb is, for it or another like it to be put back there.</summary>
    private void NotePlaces(Entity<BodyRigLimbsComponent> ent)
    {
        ent.Comp.Places.Clear();
        foreach (var (part, limb) in ent.Comp.Shows)
        {
            if (TryComp<BodyPartComponent>(limb, out var comp)
                && _body.GetParentPartAndSlotOrNull(limb) is { } at
                && ent.Comp.Parts.TryGetValue(at.Parent, out var on))
            {
                ent.Comp.Places[part] = new BodyRigPlace(on, new BodyRigSocket(at.Slot, comp.PartType, comp.Symmetry, Name(limb)));
            }
        }

        ent.Comp.Fitted = true;
        NoteAim(ent);
        UpdateSockets(ent);
    }

    /// <summary>Lists on each part of the body the limbs missing from it. A head goes back on by its own surgery.</summary>
    private void UpdateSockets(Entity<BodyRigLimbsComponent> ent)
    {
        // A body that has no limbs takes none either, so it lists nothing missing on its torso.
        if (!ent.Comp.Fitted || TerminatingOrDeleted(ent))
            return;

        var open = _body.GetBodyChildren(ent)
            .Where(part => !TerminatingOrDeleted(part.Id))
            .ToDictionary(part => part.Id, _ => new List<BodyRigSocket>());
        foreach (var (part, place) in ent.Comp.Places)
        {
            if (place.Socket.Type != BodyPartType.Head
                && !(ent.Comp.Shows.TryGetValue(part, out var limb) && open.ContainsKey(limb))
                && ent.Comp.Shows.TryGetValue(place.On, out var on)
                && open.TryGetValue(on, out var missing))
            {
                missing.Add(place.Socket);
            }
        }

        var changed = false;
        foreach (var (part, missing) in open)
        {
            changed |= !HasComp<BodyRigSocketsComponent>(part);
            var sockets = EnsureComp<BodyRigSocketsComponent>(part);
            var core = ent.Comp.Parts.TryGetValue(part, out var index) && (ent.Comp.Stays & 1UL << index) != 0;
            if (sockets.Open.SequenceEqual(missing) && sockets.Core == core)
                continue;

            sockets.Open = missing;
            sockets.Core = core;
            Dirty(part, sockets);
            changed = true;
        }

        // A lost foot slows the body.
        if (changed)
            _movement.RefreshMovementSpeedModifiers(ent);
    }

    /// <summary>A limb put where one is missing stands for that one's part, whether or not it is the same limb.</summary>
    private void Adopt(Entity<BodyRigLimbsComponent> ent, Entity<BodyPartComponent> limb)
    {
        var limbs = ent.Comp;
        if (limbs.Body is not { } rig
            || _body.GetParentPartAndSlotOrNull(limb) is not { } at
            || !limbs.Parts.TryGetValue(at.Parent, out var on))
        {
            return;
        }

        int? found = null;
        foreach (var (part, place) in limbs.Places)
        {
            if (place.On != on
                || !place.Socket.Takes(limb)
                || limbs.Shows.TryGetValue(part, out var shown) && shown != limb.Owner && CompOrNull<BodyPartComponent>(shown)?.Body == ent.Owner)
            {
                continue;
            }

            found ??= part;
            if (place.Socket.Slot != at.Slot)
                continue;

            found = part;
            break;
        }

        if (found is not { } index)
            return;

        if (limbs.Parts.TryGetValue(limb, out var former) && limbs.Shows.GetValueOrDefault(former) == limb.Owner)
            limbs.Shows.Remove(former);

        if (limbs.Shows.TryGetValue(index, out var current))
        {
            limbs.Parts.Remove(current);
            limbs.Granted.Remove(current);
        }

        limbs.Parts[limb] = index;
        limbs.Shows[index] = limb;
        limbs.Granted.Remove(limb);
        GiveAbilities(ent, limb, index, rig);
        Describe(limb, index, rig);
    }

    private void OnReattachStep(Entity<BodyRigReattachStepComponent> ent, ref SurgeryStepEvent args)
    {
        if (!TryComp<BodyRigLimbsComponent>(args.Body, out var limbs)
            || !TryComp<BodyRigSocketsComponent>(args.Part, out var sockets))
        {
            return;
        }

        foreach (var tool in args.Tools)
        {
            if (!TryComp<BodyPartComponent>(tool, out var limb)
                || limb.Body != null
                || SocketFor(limbs, sockets, (tool, limb)) is not { } socket)
            {
                continue;
            }

            var stock = HoldStock(args.Body, tool);
            if (!_body.TryCreatePartSlotAndAttach(args.Part, socket.Slot, tool, socket.Type))
            {
                stock?.Active = false;
                continue;
            }

            GiveStock(tool, stock);
            EnsureComp<BodyPartReattachedComponent>(tool);
            var attached = new BodyPartAttachedEvent((tool, limb));
            RaiseLocalEvent(args.Body, ref attached);
            return;
        }

        _popup.PopupEntity(_reattach.Misfit(sockets.Open), args.Body, args.User);
    }

    /// <summary>
    /// Keeps a limb about to be put on a fitted body from making itself a hand or foot: the body says what hangs from
    /// it, and a slot that limb would make isn't one of the body's.
    /// </summary>
    /// <returns>What the limb would have made one with, for <see cref="GiveStock"/>.</returns>
    public GenerateChildPartComponent? HoldStock(EntityUid body, EntityUid limb)
    {
        if (!IsFitted(body) || !TryComp<GenerateChildPartComponent>(limb, out var stock) || stock.Active)
            return null;

        stock.Active = true;
        return stock;
    }

    /// <summary>Puts the hand or foot a limb comes with where the body lacks one on it, if it does.</summary>
    public void GiveStock(EntityUid limb, GenerateChildPartComponent? stock)
    {
        if (stock == null || !TryComp<BodyRigSocketsComponent>(limb, out var sockets))
            return;

        var made = SpawnAttachedTo(stock.Id, Transform(limb).Coordinates);
        foreach (var socket in sockets.Open)
        {
            if (!TryComp<BodyPartComponent>(made, out var part)
                || !socket.Takes(part)
                || !_body.TryCreatePartSlotAndAttach(limb, socket.Slot, made, socket.Type))
            {
                continue;
            }

            stock.ChildPart = made;
            return;
        }

        Del(made);
    }

    /// <summary>Where a limb was on a body it came off, while that place is free and on the body.</summary>
    public (EntityUid Parent, string Slot)? OwnPlace(EntityUid body, EntityUid limb)
    {
        return TryComp<BodyRigLimbsComponent>(body, out var limbs)
               && limbs.Parts.TryGetValue(limb, out var part)
               && limbs.Places.TryGetValue(part, out var place)
               && limbs.Shows.TryGetValue(place.On, out var on)
               && TryComp<BodyRigSocketsComponent>(on, out var sockets)
               && sockets.Open.Contains(place.Socket)
            ? (on, place.Socket.Slot)
            : null;
    }

    /// <summary>The place a limb goes on a part: its own if that is free, else the first that takes one like it.</summary>
    private static BodyRigSocket? SocketFor(BodyRigLimbsComponent limbs, BodyRigSocketsComponent sockets, Entity<BodyPartComponent> limb)
    {
        if (limbs.Parts.TryGetValue(limb, out var part)
            && limbs.Places.TryGetValue(part, out var own)
            && sockets.Open.Contains(own.Socket))
        {
            return own.Socket;
        }

        foreach (var socket in sockets.Open)
        {
            if (socket.Takes(limb))
                return socket;
        }

        return null;
    }

    /// <summary>Makes the limbs put on the part work again, and heals them a little for being put on properly.</summary>
    private void OnAffixStep(Entity<BodyRigAffixStepComponent> ent, ref SurgeryStepEvent args)
    {
        foreach (var limb in _reattach.Loose(args.Part).ToList())
        {
            var enable = new BodyPartEnableChangedEvent(true);
            RaiseLocalEvent(limb, ref enable);
            _routing.TryApplyPartDamage(args.Body, limb, _body.GetHealingSpecifier(limb.Comp) * 2);
            RemComp<BodyPartReattachedComponent>(limb);
        }
    }
}
