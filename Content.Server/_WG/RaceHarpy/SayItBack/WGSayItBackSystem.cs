using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Voice;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.Speech.Components;
using Content.Shared._WG.RaceHarpy;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players.RateLimiting;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceHarpy.SayItBack;

/// <summary>
/// Lets a Harpy say the last line it heard again, in the voice it was said in. The chat line has the Harpy's own name on it
/// and names nobody else, so it can neither pass for the other person nor tell who was behind a mask.
/// </summary>
public sealed partial class WGSayItBackSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SpeechVoiceSystem _voices = default!;
    [Dependency] private WGHarpyBodySystem _body = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSayItBackComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGSayItBackComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGSayItBackComponent, WGSayItBackActionEvent>(OnAction);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
    }

    private void OnMapInit(Entity<WGSayItBackComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGSayItBackComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    #region Hearing

    /// <summary>
    /// Only what a body says aloud is kept. A whisper isn't, which is also how a radio is used and how it speaks, nor what a
    /// device says, nor a language that isn't spoken.
    /// </summary>
    private void OnSpoke(EntitySpokeEvent args)
    {
        if (args.IsWhisper || args.Channel != null || string.IsNullOrWhiteSpace(args.Message)
            || !args.Language.SpeechOverride.RequireSpeech || !HasComp<MobStateComponent>(args.Source)
            || _containers.IsEntityOrParentInContainer(args.Source))
            return;

        WGHeardLine? line = null;
        var map = Transform(args.Source).MapUid;
        var query = EntityQueryEnumerator<WGSayItBackComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var harpy, out var xform))
        {
            if (uid == args.Source || xform.MapUid != map || !Hears((uid, harpy), args))
                continue;

            line ??= new WGHeardLine(args.Message, args.Language.ID, _voices.HeardVoice(args.Source, args.Message),
                _timing.CurTime, ToPrettyString(args.Source).ToString());
            harpy.Heard = args.Message.Length > harpy.MaxLength ? line with { Words = null } : line;
        }
    }

    private bool Hears(Entity<WGSayItBackComponent> ent, EntitySpokeEvent args)
    {
        return _mobState.IsAlive(ent) && !HasComp<SleepingComponent>(ent) && !HasComp<DeafComponent>(ent)
               && !_containers.IsEntityOrParentInContainer(ent)
               && _language.CanUnderstand(ent.Owner, args.Language.ID)
               && _interaction.InRangeUnobstructed(args.Source, ent.Owner, ent.Comp.Range);
    }

    #endregion

    #region Repeating

    private void OnAction(Entity<WGSayItBackComponent> ent, ref WGSayItBackActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TrySayBack(ent);
    }

    /// <summary>Says the last line it heard again, or says why not. Each line can be said back once.</summary>
    public bool TrySayBack(Entity<WGSayItBackComponent> ent)
    {
        if (!_body.CanAct(ent))
            return false;

        var now = _timing.CurTime;
        if (now < ent.Comp.NextLine)
        {
            _body.Tell(ent, "wg-harpy-say-back-soon");
            return false;
        }

        if (ent.Comp.Heard is not { } heard || now > heard.At + ent.Comp.Memory
            || _language.GetLanguagePrototype(heard.Language) is not { } language || !_language.CanUnderstand(ent.Owner, heard.Language))
        {
            _body.Tell(ent, "wg-harpy-say-back-nothing");
            return false;
        }

        if (heard.Words is not { } words)
        {
            _body.Tell(ent, "wg-harpy-say-back-long");
            return false;
        }

        if (!MayTalk(ent) || _chat.WgSpeechMuffledByVacuum(ent, language))
        {
            _body.Tell(ent, "wg-harpy-say-back-mute");
            return false;
        }

        // The same limit as on lines a player types. It tells them itself.
        if (TryComp<ActorComponent>(ent, out var actor)
            && (_chatManager.HandleRateLimit(actor.PlayerSession) != RateLimitStatus.Allowed
                || _chatManager.WgHandleCharRateLimit(actor.PlayerSession, words.Length) != RateLimitStatus.Allowed))
            return false;

        ent.Comp.Heard = null;
        ent.Comp.NextLine = now + ent.Comp.Cooldown;
        _actions.SetCooldown(ent.Comp.ActionEntity, ent.Comp.Cooldown);
        _chat.WgSayBack(ent, words, language, heard.Speaker);
        if (heard.Voice is { } voice)
            _voices.SayInVoice(ent, words, language, voice);

        return true;
    }

    /// <summary>Whether it has the use of its own voice, without a gag over it.</summary>
    private bool MayTalk(EntityUid uid)
    {
        return _blocker.CanSpeak(uid) && !HasComp<MumbleAccentComponent>(uid);
    }

    #endregion
}