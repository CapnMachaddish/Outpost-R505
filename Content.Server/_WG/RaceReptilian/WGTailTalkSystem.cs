using Content.Server._EinsteinEngines.Language;
using Content.Server.Actions;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Shared._EinsteinEngines.Language.Components;
using Content.Shared._WG.RaceReptilian;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Gravity;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceReptilian;

/// <summary>
/// Tail talk: a loud thump anyone near hears, and a pattern that those who know Draconic and stand on the same floor
/// read through walls. Other species that know Draconic thump with a foot.
/// </summary>
public sealed partial class WGTailTalkSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGDropTailSystem _tail = default!;
    [Dependency] private WGReptilianReadySystem _ready = default!;

    private readonly HashSet<Entity<LanguageSpeakerComponent>> _near = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTailTalkComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGTailTalkComponent, ComponentShutdown>(OnShutdown);
        SubscribeNetworkEvent<WGTailThumpMessage>(OnThump);
    }

    private void OnMapInit(Entity<WGTailTalkComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGTailTalkComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    private void OnThump(WGTailThumpMessage msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } uid && TryComp<WGTailTalkComponent>(uid, out var talk))
            TryThump((uid, talk), msg.Pattern, out _);
    }

    /// <summary>Thumps a pattern, or says why not. <paramref name="readers"/> are the bodies that felt and read it.</summary>
    public bool TryThump(Entity<WGTailTalkComponent> ent, WGTailThump pattern, out List<EntityUid> readers)
    {
        readers = new List<EntityUid>();
        if (!Enum.IsDefined(pattern) || _ready.Refuses(ent))
            return false;

        var foot = ent.Comp.Foot;
        if (foot ? !HasFoot(ent) : !_tail.HasTail(ent))
        {
            _ready.Tell(ent, foot ? "wg-reptilian-thump-no-foot" : "wg-reptilian-thump-no-tail");
            return false;
        }

        if (Floor(ent) is not { } floor)
        {
            _ready.Tell(ent, "wg-reptilian-thump-no-floor");
            return false;
        }

        if (_timing.CurTime < ent.Comp.NextThump)
        {
            _ready.Tell(ent, "wg-reptilian-thump-soon");
            return false;
        }

        ent.Comp.NextThump = _timing.CurTime + ent.Comp.Cooldown;
        _chat.TryEmoteWithChat(ent, ent.Comp.Emote, forceEmote: true);
        if (foot)
            _audio.PlayPvs(ent.Comp.FootSound, ent);

        _near.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.Range, _near, LookupFlags.Uncontained);
        foreach (var other in _near)
        {
            if (other.Owner != ent.Owner &&
                Floor(other) == floor &&
                _transform.InRange(ent.Owner, other.Owner, ent.Comp.Range) &&
                _language.CanUnderstand((other.Owner, other.Comp), ent.Comp.Language) &&
                !_mobState.IsIncapacitated(other) &&
                !HasComp<SleepingComponent>(other))
                readers.Add(other);
        }

        var meaning = Loc.GetString(WGTailTalkComponent.PatternName(pattern));
        var felt = Loc.GetString(foot ? "wg-reptilian-foot-thump-felt" : "wg-reptilian-thump-felt", ("meaning", meaning));
        foreach (var reader in readers)
        {
            Tell(reader, felt);
        }

        Tell(ent, Loc.GetString(foot ? "wg-reptilian-foot-thump-sent" : "wg-reptilian-thump-sent", ("meaning", meaning)));
        _adminLog.Add(LogType.Chat, LogImpact.Low,
            $"{ToPrettyString(ent):user} thumped {pattern} with their {(foot ? "foot" : "tail"):part}, read by {readers.Count} bodies");
        return true;
    }

    /// <summary>A leg will do: a custom body may have legs without feet.</summary>
    private bool HasFoot(EntityUid uid)
    {
        return _body.BodyHasPartType(uid, BodyPartType.Foot) || _body.BodyHasPartType(uid, BodyPartType.Leg);
    }

    /// <summary>The grid whose floor the body touches, or null while it floats or is shut in something.</summary>
    private EntityUid? Floor(EntityUid uid)
    {
        return _gravity.IsWeightless(uid) || _container.IsEntityInContainer(uid) ? null : Transform(uid).GridUid;
    }

    private void Tell(EntityUid uid, string text)
    {
        if (!TryComp<ActorComponent>(uid, out var actor))
            return;

        _popup.PopupEntity(text, uid, uid, PopupType.Medium);
        var wrapped = Loc.GetString("wg-reptilian-thump-chat", ("text", text));
        _chatManager.ChatMessageToOne(ChatChannel.Emotes, text, wrapped, EntityUid.Invalid, false, actor.PlayerSession.Channel);
    }
}
