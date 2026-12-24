using System.Linq;
using Content.Server._WG.Wolfmed.Sounds;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Server.Speech.Components;
using Content.Server.Speech.EntitySystems;
using Content.Server.Speech.Muting;
using Content.Shared._WG.Performance;
using Content.Shared._WG.RaceHarpy;
using Content.Shared._WG.RaceHarpy.Repertoire;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Content.Shared.Speech.Components;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceHarpy.Repertoire;

/// <summary>
/// A Harpy's repertoire: up to six sounds learned by listening to what makes them, for the rest of the round. Each is made
/// as an emote, so whatever mutes a voice silences it.
/// </summary>
public sealed partial class WGRepertoireSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedWGLightSoundSystem _sounds = default!;
    [Dependency] private WGHarpyBodySystem _body = default!;
    [Dependency] private WolfmedBodySoundSystem _bodySounds = default!;

    private static readonly ProtoId<EmotePrototype> Emote = "WGHarpyMimic";

    private static readonly SpriteSpecifier ListenIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/ear-listen.svg.192dpi.png"));

    /// <summary>What each player has learned this round, oldest first.</summary>
    private readonly Dictionary<NetUserId, List<ProtoId<WGMimicSoundPrototype>>> _learned = new();

    /// <summary>The sound each entity prototype asked about so far makes, or null for none.</summary>
    private readonly Dictionary<string, ProtoId<WGMimicSoundPrototype>?> _bySource = new();

    private readonly HashSet<string> _blocked = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRepertoireComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGRepertoireComponent, WGMimicListenDoAfterEvent>(OnListened);
        // A mute has its say first. No voice knows this emote, but one with a sound for everything would answer it.
        SubscribeLocalEvent<WGRepertoireComponent, EmoteEvent>(OnEmote,
            before: [typeof(VocalSystem), typeof(MumbleAccentSystem), typeof(WolfmedBodySoundSystem)],
            after: [typeof(MutingSystem)]);
        SubscribeLocalEvent<WGRepertoireComponent, WGChosenEmoteEvent>(OnChosenEmote);
        SubscribeLocalEvent<WGRepertoireComponent, ScreamActionEvent>(OnScream, before: [typeof(VocalSystem)]);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        Subs.CVar(_cfg, WGHarpyCVars.BlockedSounds, OnBlockedChanged, true);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _learned.Clear();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        _bySource.Clear();
    }

    private void OnBlockedChanged(string blocked)
    {
        _blocked.Clear();
        _blocked.UnionWith(blocked.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    #region Verbs

    private void OnGetVerbs(Entity<WGRepertoireComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (args.Target == args.User)
        {
            AddOwnVerbs(ent, args.Verbs);
            return;
        }

        if (!args.CanInteract || !args.CanAccess || SoundOf(args.Target) == null)
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-harpy-listen-verb"),
            Message = Loc.GetString("wg-harpy-listen-verb-message", ("slots", ent.Comp.Slots)),
            Icon = ListenIcon,
            Act = () => TryListen(ent, target),
        });
    }

    private void AddOwnVerbs(Entity<WGRepertoireComponent> ent, SortedSet<InnateVerb> verbs)
    {
        var make = new VerbCategory("wg-harpy-repertoire-category", null);
        var forget = new VerbCategory("wg-harpy-repertoire-category-forget", null);
        foreach (var id in Learned(ent))
        {
            if (!_prototypes.TryIndex(id, out var sound))
                continue;

            var name = Loc.GetString($"{sound.Name.Id}.menu");
            verbs.Add(new InnateVerb { Text = name, Category = make, Act = () => TryMake(ent, id) });
            verbs.Add(new InnateVerb { Text = name, Category = forget, Act = () => Forget(ent, id) });
        }
    }

    #endregion

    #region Learning

    /// <summary>The sound something makes, if it is one a Harpy can learn.</summary>
    public ProtoId<WGMimicSoundPrototype>? SoundOf(EntityUid uid)
    {
        if (Prototype(uid)?.ID is not { } source)
            return null;

        if (!_bySource.TryGetValue(source, out var sound))
            _bySource[source] = sound = FindSound(source);

        return sound is { } found && !_blocked.Contains(found.Id) ? sound : null;
    }

    private ProtoId<WGMimicSoundPrototype>? FindSound(string source)
    {
        // Nearest first, so a kind of its own goes before what it is made after.
        foreach (var (parent, _) in _prototypes.EnumerateAllParents<EntityPrototype>(source, includeSelf: true))
        {
            foreach (var sound in _prototypes.EnumeratePrototypes<WGMimicSoundPrototype>())
            {
                if (sound.Sources.Contains(parent))
                    return sound.ID;
            }
        }

        return null;
    }

    /// <summary>What the player in this body has learned. Empty with nobody in it.</summary>
    public IReadOnlyList<ProtoId<WGMimicSoundPrototype>> Learned(EntityUid uid)
    {
        return TryComp<ActorComponent>(uid, out var actor) && _learned.TryGetValue(actor.PlayerSession.UserId, out var sounds)
            ? sounds.ToArray()
            : Array.Empty<ProtoId<WGMimicSoundPrototype>>();
    }

    /// <summary>Starts listening to something, or says why not.</summary>
    public bool TryListen(Entity<WGRepertoireComponent> ent, EntityUid target)
    {
        if (!CanLearn(ent, target))
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.ListenTime, new WGMimicListenDoAfterEvent(), ent, target: target)
        {
            BreakOnMove = true,
            // An animal may shuffle about while it is listened to.
            MovementThreshold = 1f,
            DistanceThreshold = ent.Comp.Reach,
            BreakOnDamage = true,
        });
    }

    private bool CanLearn(Entity<WGRepertoireComponent> ent, EntityUid target)
    {
        if (SoundOf(target) is not { } sound || !HasComp<ActorComponent>(ent) || !_body.CanAct(ent))
            return false;

        var learned = Learned(ent);
        LocId? refusal = null;
        if (learned.Contains(sound))
            refusal = "wg-harpy-listen-known";
        else if (learned.Count >= ent.Comp.Slots)
            refusal = "wg-harpy-listen-full";
        else if (HasComp<MobStateComponent>(target) && !_mobState.IsAlive(target))
            refusal = "wg-harpy-listen-silent";
        else if (!_interaction.InRangeUnobstructed(ent.Owner, target, ent.Comp.Reach))
            refusal = "wg-harpy-refuse-far";

        if (refusal is not { } text)
            return true;

        _body.Tell(ent, text);
        return false;
    }

    private void OnListened(Entity<WGRepertoireComponent> ent, ref WGMimicListenDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target || TerminatingOrDeleted(target))
            return;

        args.Handled = true;
        if (!CanLearn(ent, target) || SoundOf(target) is not { } sound || !TryComp<ActorComponent>(ent, out var actor))
            return;

        if (!_learned.TryGetValue(actor.PlayerSession.UserId, out var sounds))
            _learned[actor.PlayerSession.UserId] = sounds = new List<ProtoId<WGMimicSoundPrototype>>();

        sounds.Add(sound);
        _popup.PopupEntity(Loc.GetString("wg-harpy-listen-learned", ("sound", Loc.GetString(_prototypes.Index(sound).Name)),
            ("count", sounds.Count), ("slots", ent.Comp.Slots)), ent, ent);
    }

    /// <summary>Drops a sound to make room for another.</summary>
    public void Forget(EntityUid uid, ProtoId<WGMimicSoundPrototype> sound)
    {
        if (TryComp<ActorComponent>(uid, out var actor) && _learned.TryGetValue(actor.PlayerSession.UserId, out var sounds)
            && sounds.Remove(sound))
            _body.Tell(uid, "wg-harpy-forget");
    }

    #endregion

    #region Making a sound

    /// <summary>Makes a learned sound, or says why not. Everyone near sees who made it.</summary>
    public bool TryMake(Entity<WGRepertoireComponent> ent, ProtoId<WGMimicSoundPrototype> id)
    {
        if (!Learned(ent).Contains(id) || !_prototypes.TryIndex(id, out var sound) || !_body.CanAct(ent))
            return false;

        if (_blocked.Contains(id.Id))
        {
            _body.Tell(ent, "wg-harpy-mimic-blocked");
            return false;
        }

        if (_timing.CurTime < ent.Comp.NextSound)
        {
            _body.Tell(ent, "wg-harpy-mimic-soon");
            return false;
        }

        // What keeps someone from speaking says so itself.
        if (!_blocker.CanSpeak(ent))
            return false;

        if (HasComp<MumbleAccentComponent>(ent))
        {
            _body.Tell(ent, "wg-harpy-refuse-gagged");
            return false;
        }

        ent.Comp.Making = id;
        _chat.TryEmoteWithoutChat(ent, Emote.Id);
        if (ent.Comp.Making != null)
        {
            ent.Comp.Making = null;
            return false;
        }

        ent.Comp.NextSound = ent.Comp.NextEmote = _timing.CurTime + ent.Comp.Cooldown;
        var near = Filter.Empty().AddInRange(_transform.GetMapCoordinates(ent), ent.Comp.SeenRange);
        _popup.PopupEntity(Loc.GetString("wg-harpy-mimic", ("user", Identity.Entity(ent, EntityManager)), ("sound", Loc.GetString(sound.Name))),
            ent, near, true);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):user} made the learned sound {id}");
        return true;
    }

    /// <summary>A learned sound and the other vocal emotes a player picks share one wait. Two of those never had one.</summary>
    private bool MayVoice(Entity<WGRepertoireComponent> ent, string emote)
    {
        if (_timing.CurTime < ent.Comp.NextEmote)
        {
            _body.Tell(ent, "wg-harpy-mimic-soon");
            return false;
        }

        ent.Comp.Chosen = (emote, _timing.CurTime);
        return true;
    }

    /// <summary>Only emotes this body has a sound for count: many have none, though their category allows one.</summary>
    private void OnChosenEmote(Entity<WGRepertoireComponent> ent, ref WGChosenEmoteEvent args)
    {
        if (!args.Cancelled && args.Emote.Category.HasFlag(EmoteCategory.Vocal) && _bodySounds.GetEmoteSound(ent, args.Emote.ID) != null)
            args.Cancelled = !MayVoice(ent, args.Emote.ID);
    }

    private void OnScream(Entity<WGRepertoireComponent> ent, ref ScreamActionEvent args)
    {
        if (!args.Handled && TryComp<VocalComponent>(ent, out var vocal))
            args.Handled = !MayVoice(ent, vocal.ScreamId);
    }

    private void OnEmote(Entity<WGRepertoireComponent> ent, ref EmoteEvent args)
    {
        // A mute has handled it by now, and a silent emote costs no wait.
        if (args.Handled)
            return;

        if (ent.Comp.Chosen is { } chosen && chosen.Emote == args.Emote.ID && chosen.At == _timing.CurTime)
        {
            ent.Comp.Chosen = null;
            ent.Comp.NextSound = _timing.CurTime + ent.Comp.Cooldown;
        }

        if (args.Emote.ID != Emote.Id || ent.Comp.Making is not { } id)
            return;

        var sound = _prototypes.Index(id).Sound;
        _sounds.PlayPvs(sound, ent, sound.Params);
        ent.Comp.Making = null;
        args.Handled = true;
    }

    #endregion
}