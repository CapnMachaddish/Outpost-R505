using System.Linq;
using Content.Shared._White.Standing;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Prototypes;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.LimbTargeting;

namespace Content.Shared.Body.Systems;

public partial class SharedBodySystem
{
    /// <summary>Sets how many legs a body needs to move at full speed; 0 means legs don't matter.</summary>
    public void WgSetRequiredLegs(Entity<BodyComponent> body, int legs)
    {
        if (body.Comp.RequiredLegs == legs)
            return;

        body.Comp.RequiredLegs = legs;
        Dirty(body);
    }

    /// <summary>
    /// Moves a limb, with what hangs from it, to another part of its body without it counting as lost on the way.
    /// </summary>
    public bool WgMovePart(EntityUid part, EntityUid parent, string slot)
    {
        if (!TryComp(part, out BodyPartComponent? comp)
            || !Containers.TryGetContainingContainer((part, null, null), out var container))
        {
            return false;
        }

        // Nothing hangs from itself, nor from what hangs from it.
        if (GetBodyPartChildren(part, comp).Any(child => child.Id == parent))
            return false;

        WgCuttingLoose = true;
        try
        {
            if (!Containers.Remove(part, container, reparent: false, force: true))
                return false;
        }
        finally
        {
            WgCuttingLoose = false;
        }

        return TryCreatePartSlotAndAttach(parent, slot, part, comp.PartType);
    }

    /// <summary>Takes an empty slot off a part.</summary>
    public void WgRemoveSlot(Entity<BodyPartComponent> part, string slot)
    {
        if (!Containers.TryGetContainer(part, GetPartSlotContainerId(slot), out var container) || container.Count > 0)
            return;

        part.Comp.Children.Remove(slot);
        Containers.ShutdownContainer(container);
        Dirty(part);
    }

    /// <summary>Whether a body is drawn as a custom one, and so has that one's limbs rather than its species'.</summary>
    public bool WgHasCustomBody(EntityUid uid)
    {
        return CompOrNull<HumanoidAppearanceComponent>(uid)?.BodyRig != null;
    }

    /// <summary>Whether a custom body has something that does what hands or feet do, though it is neither.</summary>
    private bool WgServesAs(Entity<BodyComponent> body, BodyPartType type)
    {
        if (!WgHasCustomBody(body))
            return false;

        return type switch
        {
            BodyPartType.Hand => CompOrNull<HandsComponent>(body)?.Count > 0,
            BodyPartType.Foot => body.Comp.LegEntities.Count > 0 || GetBodyChildrenOfType(body, BodyPartType.Leg, body.Comp).Any(),
            _ => false,
        };
    }

    /// <summary>
    /// Drops the gloves of a custom body when the last part that holds items goes, and its shoes with the last that
    /// carries it, whatever kind of part that is. False for a head or another body, which go by the kind of the part.
    /// </summary>
    private bool WgDropWorn(Entity<BodyPartComponent> lost)
    {
        if (lost.Comp.Body is not { } uid
            || lost.Comp.PartType == BodyPartType.Head
            || !WgHasCustomBody(uid)
            || !TryComp(uid, out BodyComponent? body))
        {
            return false;
        }

        if (!TryComp(uid, out InventoryComponent? inventory))
            return true;

        // What hangs from the part goes with it. A part already off the body is no longer among the body's.
        var going = GetBodyPartChildren(lost, lost.Comp).ToList();
        var left = GetBodyChildren(uid, body).Where(part => going.All(gone => gone.Id != part.Id)).ToList();
        var hands = CompOrNull<HandsComponent>(uid);

        bool Holds((EntityUid Id, BodyPartComponent Component) part)
        {
            return part.Component.PartType == BodyPartType.Hand
                || hands != null && hands.Hands.Keys.Any(hand => hand == WgHandName(part.Component));
        }

        bool Carries((EntityUid Id, BodyPartComponent Component) part)
        {
            return part.Component.PartType is BodyPartType.Foot or BodyPartType.Leg || body.LegEntities.Contains(part.Id);
        }

        if (going.Any(Holds) && !left.Any(Holds))
            _inventory.DropSlotContents(uid, "gloves", inventory);

        if (going.Any(Carries) && !left.Any(Carries))
            _inventory.DropSlotContents(uid, "shoes", inventory);

        return true;
    }

    /// <summary>What the hand a part makes is called, as every hand is named after the slot of its part.</summary>
    private static string? WgHandName(BodyPartComponent part)
    {
        return part.ParentSlot is { } slot ? GetPartSlotContainerId(slot.Id) : null;
    }

    /// <summary>The part of a custom body that is one of its hands, if it is drawn as one.</summary>
    public EntityUid? WgPartOf(Entity<BodyComponent?> body, string hand)
    {
        // A client draws a body that enters view before its root container exists.
        if (!WgHasCustomBody(body) || !Resolve(body, ref body.Comp, logMissing: false) || body.Comp.RootContainer == null)
            return null;

        foreach (var (part, comp) in GetBodyChildren(body, body.Comp))
        {
            if (WgHandName(comp) == hand)
                return part;
        }

        return null;
    }

    /// <summary>The parts a body holds items with that aren't the hand of an arm, such as a tail. Null if there are none.</summary>
    public HashSet<EntityUid>? WgGraspers(Entity<BodyComponent> body)
    {
        if (!WgHasCustomBody(body) || !TryComp(body, out HandsComponent? hands))
            return null;

        HashSet<EntityUid>? graspers = null;
        foreach (var (part, comp) in GetBodyChildren(body, body.Comp))
        {
            if (hands.Hands.Keys.All(hand => hand != WgHandName(comp)))
                continue;

            if (comp.PartType == BodyPartType.Hand
                && GetParentPartOrNull(part) is { } on
                && CompOrNull<BodyPartComponent>(on)?.PartType == BodyPartType.Arm)
            {
                continue;
            }

            graspers ??= new HashSet<EntityUid>();
            graspers.Add(part);
        }

        return graspers;
    }

    // What a body has, asked by what its parts do rather than by what they are: a custom body may hold with a tail,
    // go on one, and have any number of limbs. These answer the same for a body of two arms and two legs.

    /// <summary>The parts a body holds items with: its hands, and whatever else a custom body holds with.</summary>
    public List<(EntityUid Id, BodyPartComponent Component)> WgHolders(Entity<BodyComponent?> body)
    {
        var holders = new List<(EntityUid Id, BodyPartComponent Component)>();
        if (!Resolve(body, ref body.Comp, logMissing: false))
            return holders;

        var graspers = WgGraspers((body, body.Comp));
        foreach (var part in GetBodyChildren(body, body.Comp))
        {
            if (part.Component.PartType == BodyPartType.Hand || graspers != null && graspers.Contains(part.Id))
                holders.Add(part);
        }

        return holders;
    }

    /// <summary>The parts that carry a body: its legs, and whatever else a custom body goes on.</summary>
    public List<(EntityUid Id, BodyPartComponent Component)> WgCarriers(Entity<BodyComponent?> body)
    {
        var carriers = new List<(EntityUid Id, BodyPartComponent Component)>();
        if (!Resolve(body, ref body.Comp, logMissing: false))
            return carriers;

        foreach (var part in GetBodyChildren(body, body.Comp))
        {
            if (part.Component.PartType == BodyPartType.Leg || body.Comp.LegEntities.Contains(part.Id))
                carriers.Add(part);
        }

        return carriers;
    }

    /// <summary>Whether a body has as many parts to carry it as it needs to go at full speed, and at least one.</summary>
    public bool WgCarriedWhole(Entity<BodyComponent?> body)
    {
        return Resolve(body, ref body.Comp, logMissing: false)
            && WgCarriers(body).Count >= Math.Max(1, body.Comp.RequiredLegs);
    }

    /// <summary>
    /// The limbs of a body: what hangs from its torso or from a segment, but its head. A hand on an arm and a foot on a
    /// leg are of that limb, not limbs themselves.
    /// </summary>
    public List<(EntityUid Id, BodyPartComponent Component)> WgLimbs(Entity<BodyComponent?> body)
    {
        var limbs = new List<(EntityUid Id, BodyPartComponent Component)>();
        if (!Resolve(body, ref body.Comp, logMissing: false))
            return limbs;

        foreach (var part in GetBodyChildren(body, body.Comp))
        {
            if (part.Component.PartType is BodyPartType.Torso or BodyPartType.Head or BodyPartType.Segment or BodyPartType.Other)
                continue;

            if (GetParentPartOrNull(part.Id) is { } on && WgIsTrunk(CompOrNull<BodyPartComponent>(on)))
                limbs.Add(part);
        }

        return limbs;
    }

    /// <summary>Whether a part, or anything that hangs from it, holds items.</summary>
    public bool WgHolds(Entity<BodyComponent?> body, EntityUid part)
    {
        var holders = WgHolders(body);
        return GetBodyPartChildren(part).Any(below => holders.Exists(holder => holder.Id == below.Id));
    }

    /// <summary>Whether a part, or anything that hangs from it, carries the body.</summary>
    public bool WgCarries(Entity<BodyComponent?> body, EntityUid part)
    {
        var carriers = WgCarriers(body);
        return GetBodyPartChildren(part).Any(below => carriers.Exists(carrier => carrier.Id == below.Id));
    }

    /// <summary>
    /// How many limbs a body has lost: those a custom body was made with, or the arms and legs its kind has. What hung
    /// from a lost limb is lost with it, and isn't counted again.
    /// </summary>
    public int WgLostLimbs(Entity<BodyComponent?> body)
    {
        if (!Resolve(body, ref body.Comp, logMissing: false))
            return 0;

        var custom = WgHasCustomBody(body);
        BodyPrototype? kind = null;
        if (!custom && body.Comp.Prototype is { } id)
            Prototypes.TryIndex(id, out kind);

        var lost = 0;
        foreach (var (part, comp) in GetBodyChildren(body, body.Comp))
        {
            if (!WgIsTrunk(comp))
                continue;

            if (custom)
            {
                lost += CompOrNull<BodyRigSocketsComponent>(part)?.Open.Count ?? 0;
                continue;
            }

            foreach (var (slot, socket) in comp.Children)
            {
                // A slot its kind leaves empty is not a loss.
                if (socket.Type is BodyPartType.Arm or BodyPartType.Leg
                    && kind?.Slots.ContainsKey(slot) != false
                    && Containers.TryGetContainer(part, GetPartSlotContainerId(slot), out var container)
                    && container.Count == 0)
                {
                    lost++;
                }
            }
        }

        return lost;
    }

    /// <summary>Whether limbs hang from a part: the torso, or a segment of a custom body.</summary>
    private static bool WgIsTrunk(BodyPartComponent? part)
    {
        return part?.PartType is BodyPartType.Torso or BodyPartType.Segment;
    }

    /// <summary>The hands that hang from an arm, on it or on arms that do.</summary>
    private List<Entity<BodyPartComponent>> WgHandsOf(EntityUid arm)
    {
        return GetBodyPartChildren(arm)
            .Where(part => part.Component.PartType == BodyPartType.Hand)
            .Select(part => new Entity<BodyPartComponent>(part.Id, part.Component))
            .ToList();
    }

    /// <summary>
    /// The parts that can come off a body: every one but its torso and head, and what the head or torso of a custom body
    /// is drawn on.
    /// </summary>
    public List<(EntityUid Id, BodyPartComponent Component)> WgSeverable(Entity<BodyComponent?> body)
    {
        var parts = new List<(EntityUid Id, BodyPartComponent Component)>();
        if (!Resolve(body, ref body.Comp, logMissing: false))
            return parts;

        foreach (var part in GetBodyChildren(body, body.Comp))
        {
            if (part.Component.PartType is not (BodyPartType.Torso or BodyPartType.Head or BodyPartType.Other)
                && CompOrNull<BodyRigSocketsComponent>(part.Id)?.Core != true)
            {
                parts.Add(part);
            }
        }

        return parts;
    }

    /// <summary>
    /// Whether a body was made without hands to do to itself what needs one, as a custom body can be. One that lost them
    /// is as helpless as any other.
    /// </summary>
    public bool WgIsHandless(EntityUid uid)
    {
        return CompOrNull<WGLimbPlacesComponent>(uid)?.Handless == true && CompOrNull<HandsComponent>(uid) is not { Count: > 0 };
    }

    /// <summary>
    /// The power to raise to what each hand multiplies something by, so that all of a custom body's hands make as much
    /// of a difference as a human's two.
    /// </summary>
    public float WgHandShare(EntityUid uid)
    {
        if (!WgHasCustomBody(uid))
            return 1;

        var hands = GetBodyChildrenOfType(uid, BodyPartType.Hand).Count();
        return hands > BodyRigRules.HumanHands ? (float) BodyRigRules.HumanHands / hands : 1;
    }

    /// <summary>
    /// What to multiply something each leg adds by, so that all of a custom body's legs make as much of a difference as
    /// a human's two.
    /// </summary>
    public float WgLegShare(EntityUid uid, BodyComponent body)
    {
        return body.RequiredLegs > 0 && WgHasCustomBody(uid) ? (float) BodyRigRules.HumanLegs / body.RequiredLegs : 1;
    }

    /// <summary>What a custom body goes at on the one leg it was made with.</summary>
    private void WgGoOnOneLeg(EntityUid uid, BodyComponent body, ref float walk, ref float sprint, ref float acceleration)
    {
        if (body.RequiredLegs != 1 || !WgHasCustomBody(uid))
            return;

        var ev = new BodyRigOneLegEvent(walk, sprint, acceleration);
        RaiseLocalEvent(uid, ref ev);
        (walk, sprint, acceleration) = (ev.Walk, ev.Sprint, ev.Acceleration);
    }

    /// <summary>Whether a hand can be used: it works, and so does every arm it hangs from.</summary>
    public bool WgHandWorks(Entity<BodyPartComponent> hand)
    {
        if (!hand.Comp.Enabled)
            return false;

        for (var on = GetParentPartOrNull(hand); on is { } part; on = GetParentPartOrNull(part))
        {
            if (TryComp(part, out BodyPartComponent? comp) && comp.PartType == BodyPartType.Arm && !comp.Enabled)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Lets a part that isn't a leg carry the body, as <c>AddLeg</c> does for legs: it counts for standing and speed.
    /// </summary>
    public void WgAddMover(Entity<BodyComponent> body, EntityUid part)
    {
        if (!body.Comp.LegEntities.Add(part))
            return;

        UpdateMovementSpeed(body, body.Comp);
        Dirty(body);
        Standing.Stand(body, force: !HasComp<LayingDownComponent>(body));
    }

    /// <summary>Whether a part carries the body, as a leg or as a custom body's part that moves it.</summary>
    public static bool WgIsMover(BodyComponent body, EntityUid part)
    {
        return body.LegEntities.Contains(part);
    }

    /// <summary>Takes back <see cref="WgAddMover"/>, as <c>RemoveLeg</c> does: with nothing left to carry it, it falls.</summary>
    public void WgRemoveMover(Entity<BodyComponent> body, EntityUid part)
    {
        if (!body.Comp.LegEntities.Remove(part))
            return;

        UpdateMovementSpeed(body, body.Comp);
        Dirty(body);
        if (body.Comp.LegEntities.Count == 0 && body.Comp.RequiredLegs > 0)
            Standing.Down(body);
    }
}
