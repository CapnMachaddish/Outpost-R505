using System.Linq;
using Content.Server.Actions;
using Content.Server.Administration.Logs;
using Content.Server.Body.Systems;
using Content.Server.Carrying;
using Content.Shared._WG.RaceReptilian;
using Content.Shared.Body.Part;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceReptilian;

/// <summary>
/// Dropping the tail breaks one pull or carry. It costs blood and the hands-free pull until the tail grows back, and never works
/// in cuffs, so it can't free anyone from them.
/// </summary>
public sealed partial class WGDropTailSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private CarryingSystem _carrying = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGReptilianLookSystem _look = default!;
    [Dependency] private WGReptilianReadySystem _ready = default!;

    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);

    private static readonly HumanoidVisualLayers[] TailLayers =
    {
        HumanoidVisualLayers.Tail,
        HumanoidVisualLayers.TailBehind,
        HumanoidVisualLayers.TailOversuit,
        HumanoidVisualLayers.TailExtras,
    };

    private TimeSpan _nextTick;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDropTailComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGDropTailComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGDropTailComponent, WGDropTailActionEvent>(OnDropTail);
        SubscribeLocalEvent<WGTailGoneComponent, ComponentShutdown>(OnTailBack);
        SubscribeLocalEvent<WGTailGoneComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGTailGoneComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGTwitchingTailComponent, MapInitEvent>(OnTailSpawned);
    }

    private void OnMapInit(Entity<WGDropTailComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGDropTailComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    private void OnDropTail(Entity<WGDropTailComponent> ent, ref WGDropTailActionEvent args)
    {
        // Handled starts the action's wait, so only a tail that came off does.
        if (!args.Handled && TryDrop(ent))
            args.Handled = true;
    }

    /// <summary>Whether the body has a tail on it now: a marking, or on a custom body a tail part.</summary>
    public bool HasTail(EntityUid uid)
    {
        if (HasComp<WGTailGoneComponent>(uid) || !TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
            return false;

        return humanoid.BodyRig != null
            ? _body.GetBodyChildrenOfType(uid, BodyPartType.Tail).Any()
            : _humanoid.TryGetTail(humanoid, out _, out _);
    }

    /// <summary>Lets the tail go and slips out of whoever is pulling or carrying the body, or says why not.</summary>
    public bool TryDrop(Entity<WGDropTailComponent> ent)
    {
        // Someone on their feet can walk out of a pull. The tail is for a body on the floor that can't.
        if (_ready.Refuses(ent, whileDowned: true))
            return false;

        if (HasComp<WGTailGoneComponent>(ent))
        {
            _ready.Tell(ent, "wg-reptilian-tail-growing");
            return false;
        }

        if (!TryComp<HumanoidAppearanceComponent>(ent, out var humanoid) ||
            !_humanoid.TryGetTail(humanoid, out var tail, out var marking))
        {
            _ready.Tell(ent, "wg-reptilian-tail-none");
            return false;
        }

        if (marking.ReplacesLayers.Count > 0)
        {
            _ready.Tell(ent, "wg-reptilian-tail-legs");
            return false;
        }

        if (Holder(ent) is not { } holder)
        {
            _ready.Tell(ent, "wg-reptilian-tail-not-held");
            return false;
        }

        if (!Release(ent, holder))
        {
            _ready.Tell(ent, "wg-reptilian-tail-stuck");
            return false;
        }

        var slippery = EnsureComp<WGSlipperyComponent>(ent);
        slippery.Holder = holder;
        slippery.Until = _timing.CurTime + ent.Comp.SlipTime;
        Dirty(ent.Owner, slippery);

        var colour = tail.MarkingColors.Count > 0 ? tail.MarkingColors[0] : humanoid.SkinColor;
        var dropped = SpawnAtPosition(ent.Comp.Dropped, Transform(ent).Coordinates);
        var tint = EnsureComp<WGSkinTintComponent>(dropped);
        tint.Color = colour;
        Dirty(dropped, tint);

        Lose((ent.Owner, humanoid), ent.Comp.RegrowTime);
        _blood.TryModifyBloodLevel(ent, -ent.Comp.BloodCost);
        _audio.PlayPvs(ent.Comp.Sound, ent);

        var user = Identity.Entity(ent, EntityManager);
        _popup.PopupEntity(Loc.GetString("wg-reptilian-tail-dropped", ("user", user), ("holder", Identity.Entity(holder, EntityManager))),
            ent, Filter.PvsExcept(ent).RemovePlayerByAttachedEntity(holder), true, PopupType.MediumCaution);
        _popup.PopupEntity(Loc.GetString("wg-reptilian-tail-dropped-self"), ent, ent, PopupType.MediumCaution);
        _popup.PopupEntity(Loc.GetString("wg-reptilian-tail-dropped-holder", ("user", user)), ent, holder, PopupType.LargeCaution);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(ent):user} dropped their tail to slip out of the hold of {ToPrettyString(holder):target}");
        return true;
    }

    /// <summary>Whoever carries or pulls the body now.</summary>
    private EntityUid? Holder(EntityUid uid)
    {
        return TryComp<BeingCarriedComponent>(uid, out var carried)
            ? carried.Carrier
            : CompOrNull<PullableComponent>(uid)?.Puller;
    }

    private bool Release(EntityUid uid, EntityUid holder)
    {
        if (HasComp<BeingCarriedComponent>(uid))
        {
            _carrying.DropCarried(holder, uid);
            return true;
        }

        // No user: a body on the floor fails the interaction check a self-release makes.
        return TryComp<PullableComponent>(uid, out var pullable) && _pulling.TryStopPull(uid, pullable);
    }

    private void Lose(Entity<HumanoidAppearanceComponent> ent, TimeSpan regrow)
    {
        var gone = EnsureComp<WGTailGoneComponent>(ent);
        gone.RegrowsAt = _timing.CurTime + regrow;

        foreach (var layer in TailLayers)
        {
            if (!ent.Comp.PermanentlyHidden.Contains(layer))
                gone.Hidden.Add(layer);
        }

        _humanoid.SetLayersVisibility((ent.Owner, ent.Comp), gone.Hidden, false);

        if (TryComp<PullerComponent>(ent, out var hold) && !hold.NeedsHands)
        {
            gone.TailPulled = true;
            _pulling.SetNeedsHands((ent.Owner, hold), true);
        }
    }

    /// <summary>The tail is back, whatever took the component off: its layers show and it pulls again.</summary>
    private void OnTailBack(Entity<WGTailGoneComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _humanoid.SetLayersVisibility(ent.Owner, ent.Comp.Hidden, true);
        if (ent.Comp.TailPulled)
            _pulling.SetNeedsHands(ent.Owner, false);
    }

    private void OnExamined(Entity<WGTailGoneComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && _look.ShowsTailBase(ent))
            args.PushMarkup(Loc.GetString("wg-reptilian-tail-examine", ("target", Identity.Entity(ent, EntityManager))));
    }

    private void OnRejuvenate(Entity<WGTailGoneComponent> ent, ref RejuvenateEvent args)
    {
        RemCompDeferred(ent, ent.Comp);
    }

    private void OnTailSpawned(Entity<WGTwitchingTailComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.StopsAt = _timing.CurTime + ent.Comp.Length;
        _appearance.SetData(ent, WGDroppedTailVisuals.Twitching, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextTick)
            return;

        _nextTick = _timing.CurTime + TickInterval;

        var bodies = EntityQueryEnumerator<WGTailGoneComponent>();
        while (bodies.MoveNext(out var uid, out var gone))
        {
            if (_timing.CurTime < gone.RegrowsAt)
                continue;

            _ready.Tell(uid, "wg-reptilian-tail-back");
            RemCompDeferred(uid, gone);
        }

        var slipped = EntityQueryEnumerator<WGSlipperyComponent>();
        while (slipped.MoveNext(out var uid, out var slippery))
        {
            if (_timing.CurTime >= slippery.Until)
                RemCompDeferred(uid, slippery);
        }

        var tails = EntityQueryEnumerator<WGTwitchingTailComponent>();
        while (tails.MoveNext(out var uid, out var twitching))
        {
            if (_timing.CurTime < twitching.StopsAt)
                continue;

            _appearance.SetData(uid, WGDroppedTailVisuals.Twitching, false);
            RemCompDeferred(uid, twitching);
        }
    }
}
