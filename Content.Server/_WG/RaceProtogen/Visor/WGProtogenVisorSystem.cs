using Content.Server._WG.BodyRig;
using Content.Server.Chat.Systems;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared._WG.Stealth;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Part;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceProtogen.Visor;

/// <summary>
/// Decides what a Protogen's visor shows: the mood it holds, for a moment what it just did, and nothing at all while
/// the visor is covered. It never changes more than twice a second.
/// </summary>
public sealed partial class WGProtogenVisorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private BodyRigSystem _bodies = default!;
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
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGProtogenVisorComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    /// <summary>A head that comes off keeps the visor its player made. On a custom body it is the body's art that shows.</summary>
    private void OnPartRemoved(Entity<WGProtogenVisorComponent> ent, ref BodyPartRemovedEvent args)
    {
        var part = args.Part;
        if (part.Comp.PartType != BodyPartType.Head || TerminatingOrDeleted(part) || TerminatingOrDeleted(ent)
            || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return;

        if (humanoid.Visor.Length == 0 || humanoid.BodyRig != null)
        {
            RemComp<WGSeveredVisorComponent>(part);
            return;
        }

        var severed = EnsureComp<WGSeveredVisorComponent>(part);
        severed.Visor = humanoid.Visor;
        severed.Head = ent.Comp.Head;
        severed.Mood = ent.Comp.DarkMood;
        severed.Markings = new(ent.Comp.Art.Keys);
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

        // The mood already held can be picked again to end a laugh early.
        if (mood == ent.Comp.Mood && !IsReacting(ent) || mood is { } wanted && (!_prototypes.TryIndex(wanted, out var proto) || proto.Name == null))
            return false;

        if (_timing.CurTime < ent.Comp.NextMood)
        {
            _ready.Tell(ent, "wg-protogen-visor-soon");
            return false;
        }

        ent.Comp.NextMood = _timing.CurTime + ent.Comp.Cooldown;
        ent.Comp.Mood = mood;
        ent.Comp.Reaction = null;
        Refresh(ent);
        return true;
    }

    private void OnEmote(Entity<WGProtogenVisorComponent> ent, ref EmoteEvent args)
    {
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
            && (humanoid.HiddenLayers.ContainsKey(HumanoidVisualLayers.Snout) || humanoid.PermanentlyHidden.Contains(HumanoidVisualLayers.Snout)))
            return false;

        return !HidesFace(uid);
    }

    /// <summary>Whether anyone can see the visor of a custom body: by where on it that is, and gone with its part.</summary>
    private bool IsVisible(EntityUid uid, BodyRigData rig, int part)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid)
            || !BodyRigRules.Showing(rig, humanoid.BodyRigPresent)[part]
            || WGVisorParts.IsUnderHeadgear(rig, part, humanoid))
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
        var see = new SeeIdentityAttemptEvent();
        RaiseLocalEvent(uid, see);
        return see.Cancelled;
    }

    /// <summary>Shows what the visor should show now. A change that comes too soon waits for the next round.</summary>
    private void Refresh(Entity<WGProtogenVisorComponent> ent)
    {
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

        var down = _mobState.IsIncapacitated(ent);
        if (down || HasComp<SleepingComponent>(ent))
            return (down ? ent.Comp.DarkMood : ent.Comp.SleepMood, look.Effect == WGVisorEffect.Pulse ? WGVisorEffect.Pulse : WGVisorEffect.None);

        return (IsReacting(ent) ? ent.Comp.Reaction : ent.Comp.Mood, look.Effect);
    }

    private bool IsReacting(Entity<WGProtogenVisorComponent> ent)
    {
        return ent.Comp.Reaction != null && _timing.CurTime < ent.Comp.ReactionUntil;
    }

    private void OnExamined(Entity<WGProtogenVisorComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.Shown is not { } shown || !_prototypes.TryIndex(shown, out var mood) || mood.Examine is not { } line || !IsVisible(ent))
            return;

        args.PushMarkup(Loc.GetString(line, ("target", Identity.Entity(ent, EntityManager))));
    }
}
