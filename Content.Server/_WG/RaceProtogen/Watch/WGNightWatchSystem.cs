using System.Linq;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.RaceProtogen.Visor;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Numob;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared._WG.RaceProtogen.Watch;
using Content.Shared._WG.Stealth;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chat;
using Content.Shared.Cuffs.Components;
using Content.Shared.Examine;
using Content.Shared.Eye;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceProtogen.Watch;

/// <summary>
/// Pings a sleeping Protogen when someone runs close by or says its name. It learns that someone is there and nothing
/// else, and only the server knows more. Steps and speech come as events other systems raise anyway.
/// </summary>
public sealed partial class WGNightWatchSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;
    [Dependency] private WGProtogenReadySystem _ready = default!;
    [Dependency] private WGProtogenVisorSystem _visor = default!;

    /// <summary>The shortest part of a name that counts as being called.</summary>
    private const int ShortestName = 3;

    private static readonly char[] Breaks = " \t\r\n.,!?;:\"'()[]{}<>/\\~*-_".ToCharArray();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGNightWatchComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGNightWatchComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGNightWatchComponent, WGNightWatchActionEvent>(OnAction);
        SubscribeLocalEvent<WGNightWatchComponent, SleepStateChangedEvent>(OnSleep);
        SubscribeLocalEvent<WGKeepingWatchComponent, WGVisorLookEvent>(OnLook);
        SubscribeLocalEvent<WGKeepingWatchComponent, ExaminedEvent>(OnExamined);

        SubscribeLocalEvent<WGBiotypeAppliedEvent>(OnBiotypeApplied);
        SubscribeLocalEvent<MobFootstepEvent>(OnFootstep);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
    }

    private void OnMapInit(Entity<WGNightWatchComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGNightWatchComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
        RemComp<WGKeepingWatchComponent>(ent);
    }

    /// <summary>A body that is all machine has no half to put to sleep.</summary>
    private void OnBiotypeApplied(ref WGBiotypeAppliedEvent args)
    {
        if (args.Biotype == WGBiotype.Synthetic && !TerminatingOrDeleted(args.Mob))
            RemComp<WGNightWatchComponent>(args.Mob);
    }

    private void OnAction(Entity<WGNightWatchComponent> ent, ref WGNightWatchActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TrySet(ent, !ent.Comp.On);
    }

    /// <summary>Has the sensors stay awake the next time its owner sleeps, or not. It can't be changed asleep.</summary>
    public bool TrySet(Entity<WGNightWatchComponent> ent, bool on)
    {
        if (_ready.Refuses(ent))
            return false;

        ent.Comp.On = on;
        _actions.SetToggled(ent.Comp.ActionEntity, on);
        _ready.Tell(ent, on ? "wg-protogen-watch-on" : "wg-protogen-watch-off");
        return true;
    }

    private void OnSleep(Entity<WGNightWatchComponent> ent, ref SleepStateChangedEvent args)
    {
        if (args.FellAsleep && ent.Comp.On && !HasComp<ForcedSleepingComponent>(ent))
            EnsureComp<WGKeepingWatchComponent>(ent);
        else
            RemComp<WGKeepingWatchComponent>(ent);
    }

    private void OnLook(Entity<WGKeepingWatchComponent> ent, ref WGVisorLookEvent args)
    {
        if (IsListening(ent))
            args.Show(WGVisorEffect.Pulse);
    }

    private void OnExamined(Entity<WGKeepingWatchComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && IsListening(ent) && _visor.IsVisible(ent))
            args.PushMarkup(Loc.GetString("wg-protogen-watch-examine", ("target", Identity.Entity(ent, EntityManager))));
    }

    /// <summary>Whether someone sleeps lightly enough to be pinged: by choice, lying down, alive and unbound.</summary>
    public bool IsListening(EntityUid uid)
    {
        return HasComp<WGKeepingWatchComponent>(uid)
               && HasComp<SleepingComponent>(uid)
               && !HasComp<ForcedSleepingComponent>(uid)
               && _mobState.IsAlive(uid)
               && _standing.IsDown(uid)
               && (!TryComp<CuffableComponent>(uid, out var cuffs) || cuffs.CuffedHandCount == 0);
    }

    /// <summary>Only raised for running feet: walking, sneaking and standing still are silent.</summary>
    private void OnFootstep(ref MobFootstepEvent args)
    {
        var query = EntityQueryEnumerator<WGKeepingWatchComponent, WGNightWatchComponent>();
        while (query.MoveNext(out var uid, out _, out var watch))
        {
            if (CanNotice((uid, watch), args.Uid, watch.Range) && HasComp<MobStateComponent>(args.Uid))
                Ping((uid, watch), "wg-protogen-watch-near");
        }
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        // Signs and light make no sound.
        if (args.IsWhisper || !args.Language.SpeechOverride.RequireSpeech)
            return;

        var query = EntityQueryEnumerator<WGKeepingWatchComponent, WGNightWatchComponent>();
        while (query.MoveNext(out var uid, out _, out var watch))
        {
            if (CanNotice((uid, watch), args.Source, watch.NameRange)
                && _language.CanUnderstand(uid, args.Language.ID)
                && Calls(args.Message, Name(uid)))
                Ping((uid, watch), "wg-protogen-watch-name");
        }
    }

    private bool CanNotice(Entity<WGNightWatchComponent> ent, EntityUid source, float range)
    {
        return source != ent.Owner
               && _timing.CurTime >= ent.Comp.NextPing
               && !TerminatingOrDeleted(source)
               && _transform.InRange(ent.Owner, source, range)
               && !IsHidden(source)
               && IsListening(ent);
    }

    /// <summary>Ghosts, admins out of sight, the phased and the cloaked never give themselves away.</summary>
    private bool IsHidden(EntityUid uid)
    {
        return HasComp<GhostComponent>(uid)
               || _cloaks.IsCloaked(uid)
               || (MetaData(uid).VisibilityMask & ~(int) (VisibilityFlags.Normal | VisibilityFlags.Subfloor | VisibilityFlags.WGAiUnseen | VisibilityFlags.WGAiFar)) != 0;
    }

    /// <summary>Whether a line has a part of a name in it as a word of its own.</summary>
    public static bool Calls(string message, string name)
    {
        var words = message.Split(Breaks, StringSplitOptions.RemoveEmptyEntries);
        return name.Split(Breaks, StringSplitOptions.RemoveEmptyEntries)
            .Where(part => part.Length >= ShortestName && !part.Equals("the", StringComparison.OrdinalIgnoreCase))
            .Any(part => words.Contains(part, StringComparer.OrdinalIgnoreCase));
    }

    private void Ping(Entity<WGNightWatchComponent> ent, LocId text)
    {
        ent.Comp.NextPing = _timing.CurTime + ent.Comp.Again;
        var message = Loc.GetString(text);
        _popup.PopupEntity(message, ent, ent, PopupType.Medium);
        if (!TryComp<ActorComponent>(ent, out var actor))
            return;

        _audio.PlayGlobal(ent.Comp.Ping, actor.PlayerSession);
        _chat.ChatMessageToOne(ChatChannel.Emotes, message, FormattedMessage.EscapeText(message), EntityUid.Invalid, false,
            actor.PlayerSession.Channel);
    }
}
