using Content.Server._WG.BodyRig;
using Content.Server.Chat.Systems;
using Content.Shared._Shitmed.Body.Part;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared._WG.Stealth;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Part;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.IdentityManagement;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceProtogen.Visor;

/// <summary>
/// Decides what a visor or a screen shows: the mood it holds, for a moment what its owner just did, over those what the body
/// reports about itself, and nothing at all while it is covered. It never changes more than twice a second.
/// </summary>
public sealed partial class WGProtogenVisorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private BodyRigSystem _bodies = default!;
    [Dependency] private HideLayerClothingSystem _hiding = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;
    [Dependency] private WGProtogenReadySystem _ready = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGProtogenVisorComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGProtogenVisorComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGProtogenVisorComponent, EmoteEvent>(OnEmote);
        SubscribeLocalEvent<WGProtogenVisorComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGProtogenVisorComponent, BodyPartRemovedEvent>(OnPartRemoved);
        SubscribeNetworkEvent<WGPickVisorMoodMessage>(OnPick);
    }

    private void OnMapInit(Entity<WGProtogenVisorComponent> ent, ref MapInitEvent args)
    {
        UpdateAction(ent);
    }

    private void OnShutdown(Entity<WGProtogenVisorComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    /// <summary>Gives a body another action for its moods, or none.</summary>
    public void SetAction(Entity<WGProtogenVisorComponent> ent, EntProtoId? action)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
        ent.Comp.ActionEntity = null;
        ent.Comp.Action = action;
        UpdateAction(ent);
    }

    /// <summary>Gives the action to a body that can hold a mood, and takes it from one that no longer can.</summary>
    private void UpdateAction(Entity<WGProtogenVisorComponent> ent)
    {
        if (ent.Comp.Action is { } action && CanHold(ent))
        {
            if (ent.Comp.ActionEntity == null)
                _actions.AddAction(ent, ref ent.Comp.ActionEntity, action);
            return;
        }

        if (ent.Comp.ActionEntity == null)
            return;

        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
        ent.Comp.ActionEntity = null;
    }

    /// <summary>Whether a body has a visor to hold a mood on. Where it is optional, its player has to have made one.</summary>
    public bool CanHold(Entity<WGProtogenVisorComponent> ent)
    {
        return !ent.Comp.Optional
            || TryComp<HumanoidAppearanceComponent>(ent, out var humanoid) && humanoid.Visor.Length > 0 && HasPlace(ent, humanoid);
    }

    /// <summary>Whether a mood is held or shown for a moment.</summary>
    public bool IsHolding(Entity<WGProtogenVisorComponent> ent)
    {
        return ent.Comp.Mood != null || IsReacting(ent);
    }

    /// <summary>Whether there is a head, or a part of a custom body, to show a visor on.</summary>
    private bool HasPlace(Entity<WGProtogenVisorComponent> ent, HumanoidAppearanceComponent humanoid)
    {
        return humanoid.BodyRig != null && _bodies.BodyOf(ent) is { } rig
            ? WGVisorParts.Find(rig) >= 0
            : WGVisorHeads.Find(ent.Comp, humanoid) != null;
    }

    /// <summary>A head that comes off keeps the visor its player made. On a custom body it is the body's art that shows.</summary>
    private void OnPartRemoved(Entity<WGProtogenVisorComponent> ent, ref BodyPartRemovedEvent args)
    {
        var part = args.Part;
        if (part.Comp.PartType != BodyPartType.Head || TerminatingOrDeleted(part) || TerminatingOrDeleted(ent)
            || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return;

        // The head can have taken its markings along by now.
        var markings = new List<List<Marking>>(humanoid.MarkingSet.Markings.Values);
        if (TryComp<BodyPartAppearanceComponent>(part, out var look))
            markings.AddRange(look.Markings.Values);

        if (humanoid.Visor.Length == 0 || humanoid.BodyRig != null || WGVisorHeads.Find(ent.Comp, markings) is not { } head)
        {
            RemComp<WGSeveredVisorComponent>(part);
            return;
        }

        var severed = EnsureComp<WGSeveredVisorComponent>(part);
        severed.Visor = humanoid.Visor;
        severed.Head = head;
        severed.Mood = ent.Comp.DarkMood;
        severed.Markings.Clear();
        foreach (var worn in markings)
        {
            foreach (var marking in worn)
            {
                if (WGVisorHeads.Replaces(ent.Comp, marking.MarkingId))
                    severed.Markings.Add(marking.MarkingId);
            }
        }

        Dirty(part, severed);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var query = EntityQueryEnumerator<WGProtogenVisorComponent>();
        while (query.MoveNext(out var uid, out var visor))
        {
            Refresh((uid, visor));
        }
    }

    private void OnPick(WGPickVisorMoodMessage msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } uid && TryComp<WGProtogenVisorComponent>(uid, out var visor))
            TryHold((uid, visor), msg.Mood);
    }

    /// <summary>Holds a mood on the visor, or lets go of it with null.</summary>
    public bool TryHold(Entity<WGProtogenVisorComponent> ent, ProtoId<WGVisorMoodPrototype>? mood)
    {
        if (_ready.Refuses(ent))
            return false;

        if (!CanHold(ent))
        {
            _ready.Tell(ent, "wg-visor-none", WGVisorHeads.Name(ent.Comp.Kind));
            return false;
        }

        // The mood already held can be picked again to end a laugh early.
        if (mood == ent.Comp.Mood && !IsReacting(ent) || mood is { } wanted && (!_prototypes.TryIndex(wanted, out var proto) || proto.Name == null))
            return false;

        var attempt = new WGVisorHoldAttemptEvent();
        if (_timing.CurTime >= ent.Comp.NextMood)
            RaiseLocalEvent(ent, ref attempt);
        if (_timing.CurTime < ent.Comp.NextMood || attempt.Cancelled)
        {
            _ready.Tell(ent, "wg-protogen-visor-soon", WGVisorHeads.Name(ent.Comp.Kind));
            return false;
        }

        ent.Comp.NextMood = _timing.CurTime + ent.Comp.Cooldown;
        ent.Comp.Mood = mood;
        ent.Comp.Reaction = null;
        Refresh(ent);
        return true;
    }

    /// <summary>Lets go of a mood without a word, for something else its owner put up.</summary>
    public void LetGo(Entity<WGProtogenVisorComponent> ent)
    {
        ent.Comp.Mood = null;
        ent.Comp.Reaction = null;
        Refresh(ent);
    }

    private void OnEmote(Entity<WGProtogenVisorComponent> ent, ref EmoteEvent args)
    {
        if (!CanHold(ent))
            return;

        if (ent.Comp.Mood is { } held && _prototypes.TryIndex(held, out var holding) && holding.Hides)
            return;

        foreach (var mood in _prototypes.EnumeratePrototypes<WGVisorMoodPrototype>())
        {
            if (!mood.Emotes.Contains(args.Emote.ID))
                continue;

            ent.Comp.Reaction = mood.ID;
            ent.Comp.ReactionUntil = _timing.CurTime + ent.Comp.ReactionTime;
            Refresh(ent);
            return;
        }
    }

    /// <summary>
    /// Whether anyone can see the visor: no mask, helmet or cloak is over it. What belongs on a visor asks this first.
    /// </summary>
    public bool IsVisible(EntityUid uid)
    {
        if (_cloaks.IsCloaked(uid))
            return false;

        if (_bodies.BodyOf(uid) is { } rig && WGVisorParts.Find(rig) is >= 0 and var part)
            return IsVisible(uid, rig, part);

        if (TryComp<HumanoidAppearanceComponent>(uid, out var humanoid)
            && TryComp<WGProtogenVisorComponent>(uid, out var visor)
            && WGVisorHeads.IsCovered(visor, humanoid))
            return false;

        return !HidesFace(uid);
    }

    private SlotFlags CoveredBy(EntityUid uid)
    {
        return CompOrNull<WGProtogenVisorComponent>(uid)?.CoveredBy ?? SlotFlags.All;
    }

    /// <summary>Whether anyone can see the visor of a custom body: by where on it that is, and gone with its part.</summary>
    private bool IsVisible(EntityUid uid, BodyRigData rig, int part)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid)
            || !BodyRigRules.Showing(rig, humanoid.BodyRigPresent)[part]
            || WGVisorParts.IsUnderHeadgear(rig, part, humanoid, CoveredBy(uid)))
            return false;

        if (WGVisorParts.IsOnFace(rig, part))
        {
            // What hides a face but is drawn nowhere on this body leaves the visor in sight.
            var unseen = rig.GetAnchor(BodyRigAnchorSlot.Mask)?.Hidden == true || rig.GetAnchor(BodyRigAnchorSlot.Head)?.Hidden == true;
            return unseen || !HidesFace(uid);
        }

        foreach (var slot in BodyRigRules.WarpedSlots)
        {
            if (_inventory.TryGetSlotEntity(uid, slot, out _) && WGVisorParts.IsUnderGarment(rig, part, slot))
                return false;
        }

        return true;
    }

    private bool HidesFace(EntityUid uid)
    {
        if (TryComp<WGProtogenVisorComponent>(uid, out var visor) && !visor.HiddenWithFace)
            return false;

        var see = new SeeIdentityAttemptEvent();
        RaiseLocalEvent(uid, see);
        return see.Cancelled;
    }

    /// <summary>Shows what the visor should show now. A change that comes too soon waits for the next round.</summary>
    public void Refresh(Entity<WGProtogenVisorComponent> ent)
    {
        UpdateAction(ent);
        if (ent.Comp.Optional
            && TryComp<HumanoidAppearanceComponent>(ent, out var humanoid)
            && ent.Comp.Hides != humanoid.Visor.Length > 0)
        {
            ent.Comp.Hides = !ent.Comp.Hides;
            _hiding.WgHideAgain(ent);
        }

        var (shown, effect) = Look(ent);
        if (shown == ent.Comp.Shown && effect == ent.Comp.Effect || _timing.CurTime < ent.Comp.NextLook)
            return;

        ent.Comp.NextLook = _timing.CurTime + Interval;
        ent.Comp.Shown = shown;
        ent.Comp.Effect = effect;
        Dirty(ent);
    }

    private (ProtoId<WGVisorMoodPrototype>? Shown, WGVisorEffect Effect) Look(Entity<WGProtogenVisorComponent> ent)
    {
        // Nothing about a covered visor is sent to anyone.
        if (!IsVisible(ent))
            return (null, WGVisorEffect.None);

        var look = new WGVisorLookEvent(WGVisorEffect.None);
        RaiseLocalEvent(ent, ref look);
        if (look.Status is { } status && CanReport(ent))
            return (status, WGVisorEffect.None);

        // The marking of a body whose player made no visor stays as it is.
        if (!CanHold(ent))
            return (null, WGVisorEffect.None);

        var down = _mobState.IsIncapacitated(ent);
        if (down || HasComp<SleepingComponent>(ent))
            return (down ? ent.Comp.DarkMood : ent.Comp.SleepMood, look.Effect == WGVisorEffect.Pulse ? WGVisorEffect.Pulse : WGVisorEffect.None);

        return (IsReacting(ent) ? ent.Comp.Reaction : ent.Comp.Mood, look.Effect);
    }

    /// <summary>
    /// Whether what a body reports is shown here: on the visor its player made, or on the part of a custom body, which has no
    /// marking to show it on.
    /// </summary>
    private bool CanReport(Entity<WGProtogenVisorComponent> ent)
    {
        return TryComp<HumanoidAppearanceComponent>(ent, out var humanoid)
            && (humanoid.Visor.Length > 0 || humanoid.BodyRig != null)
            && HasPlace(ent, humanoid);
    }

    private bool IsReacting(Entity<WGProtogenVisorComponent> ent)
    {
        return ent.Comp.Reaction != null && _timing.CurTime < ent.Comp.ReactionUntil;
    }

    private void OnExamined(Entity<WGProtogenVisorComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.Shown is not { } shown || !_prototypes.TryIndex(shown, out var mood) || mood.Examine is not { } line || !IsVisible(ent))
            return;

        args.PushMarkup(Loc.GetString(line, ("target", Identity.Entity(ent, EntityManager)), WGVisorHeads.Name(ent.Comp.Kind)));
    }
}
