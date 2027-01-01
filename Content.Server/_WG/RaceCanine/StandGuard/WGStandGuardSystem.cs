using Content.Server._WG.FarCall;
using Content.Server._WG.Numob;
using Content.Server._WG.RaceCanine.Pack;
using Content.Server._WG.Vigil;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Numob;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared._WG.Vigil;
using Content.Shared.Chat;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Localizations;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceCanine.StandGuard;

/// <summary>
/// Standing guard: a vigil kept beside a door or a person. It tells which side a stranger's steps come from, leaves the
/// pack out, ends when the guard uses its hands or strikes, and turns a bark into a warning for the pack.
/// </summary>
public sealed partial class WGStandGuardSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCanineMouthSystem _mouth = default!;
    [Dependency] private WGFarCallSystem _calls = default!;
    [Dependency] private WGPackSystem _pack = default!;
    [Dependency] private WGVigilSystem _vigil = default!;

    private const string Bark = "Bark";

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/shield-halved.svg.192dpi.png"));

    private readonly HashSet<EntityUid> _guards = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobFootstepEvent>(OnFootstep, after: [typeof(WGVigilSystem)]);
        SubscribeLocalEvent<WGStandGuardComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGStandGuardComponent, WGVigilDoAfterEvent>(OnSettled);
        SubscribeLocalEvent<WGStandGuardComponent, WGVigilSensedEvent>(OnSensed);
        SubscribeLocalEvent<WGStandGuardComponent, WGVigilEndedEvent>(OnEnded);
        SubscribeLocalEvent<WGStandGuardComponent, EmoteEvent>(OnEmote);
        SubscribeLocalEvent<WGStandGuardComponent, ComponentShutdown>(OnShutdown);

        SubscribeLocalEvent<WGStandGuardComponent, DidEquipHandEvent>(OnEquipHand);
        SubscribeLocalEvent<WGStandGuardComponent, DidUnequipHandEvent>(OnUnequipHand);
        SubscribeLocalEvent<WGStandGuardComponent, UserActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<WGStandGuardComponent, ContactInteractionEvent>(OnContact);
        SubscribeLocalEvent<WGStandGuardComponent, MeleeAttackEvent>(OnStrike);
        SubscribeLocalEvent<UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<MobGunHeardEvent>(OnShot);
    }

    private void OnGetVerbs(Entity<WGStandGuardComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var target = args.Target;
        if (!args.CanInteract || target == args.User || !CanGuard(target) || HasComp<WGVigilActiveComponent>(ent)
            || !_transform.InRange(ent.Owner, target, ent.Comp.Range))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryGuard(ent, target),
            Text = Loc.GetString("wg-canine-guard-verb"),
            Message = Loc.GetString("wg-canine-guard-verb-message"),
            Icon = VerbIcon,
        });
    }

    private bool CanGuard(EntityUid uid)
    {
        return HasComp<DoorComponent>(uid) || HasComp<MobStateComponent>(uid);
    }

    /// <summary>Settles down to guard something in reach.</summary>
    public bool TryGuard(Entity<WGStandGuardComponent> ent, EntityUid target)
    {
        if (!TryComp<WGVigilComponent>(ent, out var vigil) || !CanGuard(target) || !_mouth.CanAct(ent))
            return false;

        if (!_transform.InRange(ent.Owner, target, ent.Comp.Range))
        {
            _popup.PopupEntity(Loc.GetString("wg-canine-guard-far"), ent, ent);
            return false;
        }

        if (!_vigil.TryStart((ent, vigil)))
            return false;

        ent.Comp.Guarded = target;
        ent.Comp.Heard = null;
        ent.Comp.NextCue = TimeSpan.Zero;
        _guards.Add(ent);
        _popup.PopupEntity(Loc.GetString("wg-canine-guard-start", ("target", Identity.Entity(target, EntityManager))), ent, ent);
        return true;
    }

    private void OnSettled(Entity<WGStandGuardComponent> ent, ref WGVigilDoAfterEvent args)
    {
        if (args.Cancelled)
            Forget(ent);
    }

    /// <summary>Friends come and go unremarked. The vigil has noted the step already, so it is taken out again.</summary>
    private void OnFootstep(ref MobFootstepEvent args)
    {
        foreach (var guard in _guards)
        {
            if (TryComp<WGVigilActiveComponent>(guard, out var active) && active.Contacts.ContainsKey(args.Uid)
                && (args.Uid == Comp<WGStandGuardComponent>(guard).Guarded || _pack.Friends(guard).Contains(args.Uid)))
                active.Contacts.Remove(args.Uid);
        }
    }

    private void OnSensed(Entity<WGStandGuardComponent> ent, ref WGVigilSensedEvent args)
    {
        if (args.Contacts.Count == 0)
            return;

        if (ent.Comp.Guarded is not { } guarded || TerminatingOrDeleted(guarded)
            || !_transform.InRange(ent.Owner, guarded, ent.Comp.Range))
        {
            _popup.PopupEntity(Loc.GetString("wg-canine-guard-gone"), ent, ent);
            _vigil.Stop(ent, false);
            return;
        }

        // The nearest comes first. Its place is turned with the floor.
        var offset = _transform.GetWorldRotation(Transform(ent).ParentUid).RotateVec(args.Contacts[0].Offset);
        var way = _calls.WayTo(ent, offset);
        if (way == ent.Comp.Heard && _timing.CurTime < ent.Comp.NextCue)
            return;

        ent.Comp.Heard = way;
        ent.Comp.NextCue = _timing.CurTime + ent.Comp.CueAgain;
        _audio.PlayEntity(ent.Comp.Cue, ent, ent);
        _popup.PopupEntity(way is { } side
            ? Loc.GetString("wg-canine-guard-steps", ("direction", SideName(side)))
            : Loc.GetString("wg-canine-guard-steps-here"), ent, ent, PopupType.Medium);
    }

    private void OnEnded(Entity<WGStandGuardComponent> ent, ref WGVigilEndedEvent args)
    {
        Forget(ent);
    }

    private void OnShutdown(Entity<WGStandGuardComponent> ent, ref ComponentShutdown args)
    {
        Forget(ent);
    }

    private void Forget(Entity<WGStandGuardComponent> ent)
    {
        _guards.Remove(ent);
        ent.Comp.Guarded = null;
    }

    #region Warning

    private void OnEmote(Entity<WGStandGuardComponent> ent, ref EmoteEvent args)
    {
        if (args.Emote.ID == Bark)
            Warn(ent);
    }

    /// <summary>
    /// Warns the pack and whoever is guarded, if a bark carries to them. Returns how many were, which the guard is not told.
    /// </summary>
    public int Warn(Entity<WGStandGuardComponent> ent)
    {
        if (!HasComp<WGVigilActiveComponent>(ent) || ent.Comp.Guarded is not { } guarded || _timing.CurTime < ent.Comp.NextWarning)
            return 0;

        ent.Comp.NextWarning = _timing.CurTime + ent.Comp.WarnAgain;
        // The same whether anyone heard it or not, or a bark would tell who is near.
        _popup.PopupEntity(Loc.GetString("wg-canine-guard-warned"), ent, ent);
        var friends = _pack.Friends(ent);
        if (HasComp<MobStateComponent>(guarded))
            friends.Add(guarded);

        var warned = 0;
        foreach (var friend in friends)
        {
            if (TerminatingOrDeleted(friend) || HasComp<DeafComponent>(friend) || _mobState.IsIncapacitated(friend)
                || _calls.Reach(ent, friend, ent.Comp.WarnRange, 0f) == null)
                continue;

            warned++;
            var name = Identity.Name(ent, EntityManager);
            var message = _calls.WayTo(friend, ent) is { } way
                ? Loc.GetString("wg-canine-guard-warning", ("name", name), ("direction", SideName(way)))
                : Loc.GetString("wg-canine-guard-warning-here", ("name", name));
            _popup.PopupEntity(message, friend, friend, PopupType.LargeCaution);
            if (TryComp<ActorComponent>(friend, out var actor))
            {
                _chat.ChatMessageToOne(ChatChannel.Emotes, message, FormattedMessage.EscapeText(message), EntityUid.Invalid, false,
                    actor.PlayerSession.Channel);
            }
        }

        return warned;
    }

    private static string SideName(Direction direction)
    {
        return ContentLocalizationManager.FormatDirection(direction).ToLowerInvariant();
    }

    #endregion

    #region Idle hands

    private void OnEquipHand(Entity<WGStandGuardComponent> ent, ref DidEquipHandEvent args)
    {
        Stir(ent);
    }

    private void OnUnequipHand(Entity<WGStandGuardComponent> ent, ref DidUnequipHandEvent args)
    {
        Stir(ent);
    }

    private void OnActivate(Entity<WGStandGuardComponent> ent, ref UserActivateInWorldEvent args)
    {
        Stir(ent);
    }

    private void OnStrike(Entity<WGStandGuardComponent> ent, ref MeleeAttackEvent args)
    {
        Stir(ent);
    }

    /// <summary>
    /// An item that acts at a distance touches only the hand that holds it. Being touched by someone else raises this
    /// too, and doesn't count.
    /// </summary>
    private void OnContact(Entity<WGStandGuardComponent> ent, ref ContactInteractionEvent args)
    {
        if (_guards.Contains(ent) && _hands.IsHolding(ent.Owner, args.Other))
            Stir(ent);
    }

    private void OnUseInHand(UseInHandEvent args)
    {
        Stir(args.User);
    }

    private void OnInteractHand(InteractHandEvent args)
    {
        Stir(args.User);
    }

    private void OnInteractUsing(InteractUsingEvent args)
    {
        Stir(args.User);
    }

    /// <summary>Raised for every shot, suppressed or not.</summary>
    private void OnShot(ref MobGunHeardEvent args)
    {
        Stir(args.User);
    }

    /// <summary>A guard did something with its hands: it stops listening, or stops settling down to.</summary>
    private void Stir(EntityUid uid)
    {
        if (!_guards.Contains(uid))
            return;

        _vigil.Stop(uid);
        if (!TryComp<DoAfterComponent>(uid, out var doAfters))
            return;

        foreach (var doAfter in doAfters.DoAfters.Values)
        {
            if (doAfter.Args.Event is not WGVigilDoAfterEvent || doAfter.Cancelled || doAfter.Completed)
                continue;

            _doAfter.Cancel(doAfter.Id, doAfters);
            return;
        }
    }

    #endregion
}
