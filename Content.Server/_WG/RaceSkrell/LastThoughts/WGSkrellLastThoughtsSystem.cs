using System.Linq;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Lattice;
using Content.Server._WG.RaceSkrell.Depth;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.Radio.EntitySystems;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._EinsteinEngines.Silicon.Components;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.RaceSkrell.LastThoughts;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Jittering;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Stunnable;
using Robust.Server.Player;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceSkrell.LastThoughts;

/// <summary>
/// Last Thoughts: a Skrell hears the last lines someone said and heard before they died, without names. The server keeps one
/// list of what was said aloud in the last minute, only while a Skrell is about, and copies five lines of it when someone goes
/// down.
/// </summary>
public sealed partial class WGSkrellLastThoughtsSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;
    [Dependency] private WGSkrellDepthSystem _depth = default!;
    [Dependency] private WGSkrellMindSystem _minds = default!;
    [Dependency] private WolfmedLifeSystem _life = default!;

    /// <summary>How far back from a death the lines go, and how many of them are kept.</summary>
    private static readonly TimeSpan FinalMinute = TimeSpan.FromMinutes(1);
    private const int MostLines = 5;

    /// <summary>How long after a death there is something left to hear.</summary>
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(15);

    /// <summary>The most lines the server holds at once, whatever is said in a minute.</summary>
    private const int MostHeard = 400;

    /// <summary>Damage of one kind that is what someone died of, even if it was the blood or the air that ran out.</summary>
    private const float Telling = 25f;

    private static readonly TimeSpan CleanEvery = TimeSpan.FromSeconds(15);

    private readonly Queue<Heard> _heard = new();
    private TimeSpan _nextClean;

    /// <summary>How many lines are held for everyone together.</summary>
    public int HeldLines => _heard.Count;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        // A radio that takes a line clears its channel, and the line would look like one said aloud.
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke, before: new[] { typeof(HeadsetSystem), typeof(RadioSystem) });
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<WGSkrellThoughtReaderComponent, WGSkrellLastThoughtsActionEvent>(OnAction);
        SubscribeLocalEvent<WGSkrellThoughtReaderComponent, WGSkrellLastThoughtsDoAfterEvent>(OnListened);
    }

    #region Remembering

    // Only what a living throat says aloud. A radio, a recorder or any other device has no mob state, and words typed for a
    // radio, a private channel or the staff never come here.
    private void OnSpoke(EntitySpokeEvent args)
    {
        if (args.Channel != null || !args.Language.SpeechOverride.RequireSpeech || !HasComp<MobStateComponent>(args.Source)
            || Count<WGSkrellThoughtReaderComponent>() == 0)
            return;

        var range = args.IsWhisper ? ChatSystem.WhisperClearRange : ChatSystem.VoiceRange;
        var from = Transform(args.Source).Coordinates;
        HashSet<EntityUid>? hearers = null;
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is { } uid && CanHear(uid, args.Source, from, range))
                (hearers ??= new HashSet<EntityUid>()).Add(uid);
        }

        if (hearers == null)
            return;

        Forget();
        if (_heard.Count >= MostHeard)
            _heard.Dequeue();

        _heard.Enqueue(new Heard(_timing.CurTime, args.Source, GetVoice(args.Source), args.Message, args.Language.ID, hearers));
    }

    private bool CanHear(EntityUid uid, EntityUid source, EntityCoordinates from, float range)
    {
        if (!HasComp<MobStateComponent>(uid) || !_mobState.IsAlive(uid) || HasComp<SleepingComponent>(uid))
            return false;

        return uid == source || !HasComp<DeafComponent>(uid) && _transform.InRange(Transform(uid).Coordinates, from, range);
    }

    /// <summary>How a voice sounds. One that isn't the speaker's own says nothing about them.</summary>
    private WGVoiceKind GetVoice(EntityUid source)
    {
        var name = new TransformSpeakerNameEvent(source, Name(source));
        RaiseLocalEvent(source, name);
        if (name.WgDisguised)
            return WGVoiceKind.Plain;

        if (HasComp<SiliconComponent>(source) || HasComp<BorgChassisComponent>(source))
            return WGVoiceKind.Metallic;

        return CompOrNull<HumanoidAppearanceComponent>(source)?.Sex switch
        {
            Sex.Male => WGVoiceKind.Low,
            Sex.Female => WGVoiceKind.High,
            _ => WGVoiceKind.Plain,
        };
    }

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        var body = args.Target;
        if (args.NewMobState == args.OldMobState)
            return;

        if (args.NewMobState is not (MobState.Critical or MobState.Dead))
        {
            RemComp<WGSkrellLastThoughtsComponent>(body);
            return;
        }

        // Someone with a face of their own, whether or not the player is still there. No critters.
        if (!HasComp<HumanoidAppearanceComponent>(body) || Count<WGSkrellThoughtReaderComponent>() == 0)
            return;

        // Most people are out cold for minutes before they die, and hear nothing then. What they had when they went down is
        // what they die with.
        if (args.NewMobState == MobState.Critical || !HasComp<WGSkrellLastThoughtsComponent>(body))
        {
            Forget();
            var fresh = EnsureComp<WGSkrellLastThoughtsComponent>(body);
            fresh.Until = null;
            fresh.Heard = false;
            fresh.Lines = _heard.Where(line => line.Hearers.Contains(body)).TakeLast(MostLines).Select(line => Recall(body, line)).ToList();
        }

        if (args.NewMobState != MobState.Dead)
            return;

        var thoughts = Comp<WGSkrellLastThoughtsComponent>(body);
        thoughts.Until = _timing.CurTime + Fresh;
        thoughts.Feel = GetFeel(body);
    }

    private WGLastThought Recall(EntityUid body, Heard line)
    {
        if (line.Source == body)
            return new WGLastThought(WGVoiceKind.Own, line.Text);

        return new WGLastThought(line.Voice, _language.CanUnderstand(body, line.Language) ? line.Text : null);
    }

    /// <summary>What killed them, from their wounds first and from what gave out second.</summary>
    private WGDeathFeel GetFeel(EntityUid body)
    {
        // The bruises of a hull breach aren't what it felt like.
        var source = CompOrNull<WolfmedConsciousnessComponent>(body)?.CauseSource ?? WolfmedCauseSource.None;
        if (source == WolfmedCauseSource.Vacuum)
            return WGDeathFeel.Air;

        var wound = WGDeathFeel.Unclear;
        var deepest = 0f;
        var lack = WGDeathFeel.Unclear;
        var least = 0f;
        if (TryComp<DamageableComponent>(body, out var damageable))
        {
            foreach (var (type, amount) in damageable.Damage.DamageDict)
            {
                var feel = GetFeel(type);
                var worth = amount.Float();
                if (feel is WGDeathFeel.Air or WGDeathFeel.Blood)
                {
                    if (worth > least)
                        (lack, least) = (feel, worth);
                }
                else if (feel != WGDeathFeel.Unclear && worth > deepest)
                {
                    (wound, deepest) = (feel, worth);
                }
            }
        }

        if (deepest >= Telling)
            return wound;

        return source switch
        {
            WolfmedCauseSource.Airway or WolfmedCauseSource.Lungs or WolfmedCauseSource.ArrestOxygen => WGDeathFeel.Air,
            WolfmedCauseSource.Circulation or WolfmedCauseSource.ArrestBlood => WGDeathFeel.Blood,
            WolfmedCauseSource.Toxin or WolfmedCauseSource.Sepsis or WolfmedCauseSource.Sedation or WolfmedCauseSource.ArrestSepsis
                or WolfmedCauseSource.ArrestToxin => WGDeathFeel.Poison,
            WolfmedCauseSource.Heat or WolfmedCauseSource.ArrestHeat => WGDeathFeel.Heat,
            WolfmedCauseSource.ArrestCold => WGDeathFeel.Cold,
            WolfmedCauseSource.ArrestShock => WGDeathFeel.Shock,
            _ => least > deepest ? lack : wound,
        };
    }

    private static WGDeathFeel GetFeel(string damage) => damage switch
    {
        "Cold" => WGDeathFeel.Cold,
        "Heat" => WGDeathFeel.Heat,
        "Slash" => WGDeathFeel.Blade,
        "Blunt" => WGDeathFeel.Blow,
        "Piercing" => WGDeathFeel.Shot,
        "Asphyxiation" => WGDeathFeel.Air,
        "Bloodloss" => WGDeathFeel.Blood,
        "Poison" or "Caustic" => WGDeathFeel.Poison,
        "Shock" => WGDeathFeel.Shock,
        "Radiation" => WGDeathFeel.Radiation,
        _ => WGDeathFeel.Unclear,
    };

    /// <summary>Drops what is older than a minute.</summary>
    private void Forget()
    {
        var oldest = _timing.CurTime - FinalMinute;
        while (_heard.TryPeek(out var line) && line.Time < oldest)
        {
            _heard.Dequeue();
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextClean)
            return;

        _nextClean = now + CleanEvery;
        Forget();
        var query = EntityQueryEnumerator<WGSkrellLastThoughtsComponent>();
        while (query.MoveNext(out var uid, out var thoughts))
        {
            if (thoughts.Until is { } until && now >= until)
                RemCompDeferred<WGSkrellLastThoughtsComponent>(uid);
        }
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _heard.Clear();
        _nextClean = TimeSpan.Zero;
    }

    #endregion

    #region Listening

    private void OnAction(Entity<WGSkrellThoughtReaderComponent> ent, ref WGSkrellLastThoughtsActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryListen(ent, args.Target);
    }

    /// <summary>Kneels by someone and begins to listen, or tells the Skrell why not.</summary>
    public bool TryListen(Entity<WGSkrellThoughtReaderComponent> ent, EntityUid target)
    {
        if (Refusal(ent, target) is { } reason)
        {
            _popup.PopupEntity(reason, ent, ent);
            return false;
        }

        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.ListenTime, new WGSkrellLastThoughtsDoAfterEvent(),
            ent, target: target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            DistanceThreshold = _minds.GetNumbers(ent.Owner, WGSkrellPower.LastThoughts)?.Reach,
        });
        if (!started)
            return false;

        var body = Identity.Entity(target, EntityManager);
        _popup.PopupEntity(Loc.GetString("wg-last-thoughts-start", ("body", body)), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-last-thoughts-start-others", ("skrell", Identity.Entity(ent, EntityManager)), ("body", body)),
            ent, Filter.PvsExcept(ent), true);
        return true;
    }

    private string? Refusal(Entity<WGSkrellThoughtReaderComponent> ent, EntityUid target)
    {
        if (!_minds.CanUse(ent.Owner, WGSkrellPower.LastThoughts, out var numbers, out var reason))
            return reason;

        if (_inventory.TryGetSlotEntity(ent, "gloves", out _))
            return Loc.GetString("wg-last-thoughts-gloves");

        if (_minds.CannotTouch(ent, target, numbers) is { } far)
            return far;

        // Whether they are dead shows only once it has listened, so that playing dead isn't seen through with a click.
        return target == ent.Owner || !HasComp<MobStateComponent>(target) || _minds.IsUpright(target)
            ? Loc.GetString("wg-last-thoughts-not-lying")
            : null;
    }

    private void OnListened(Entity<WGSkrellThoughtReaderComponent> ent, ref WGSkrellLastThoughtsDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target || TerminatingOrDeleted(target))
            return;

        args.Handled = true;
        var reason = Refusal(ent, target);
        if (reason == null && !_mobState.IsDead(target))
            reason = Loc.GetString("wg-last-thoughts-alive");

        if (reason == null && _life.GetBrainOrgan(target) == null)
            reason = Loc.GetString("wg-last-thoughts-no-head");

        TryComp<WGSkrellLastThoughtsComponent>(target, out var thoughts);
        if (reason == null && (thoughts?.Until is not { } until || _timing.CurTime >= until))
            reason = Loc.GetString("wg-last-thoughts-silence");
        else if (reason == null && thoughts!.Heard)
            reason = Loc.GetString("wg-last-thoughts-read");

        if (reason != null)
        {
            _popup.PopupEntity(reason, ent, ent);
            return;
        }

        _minds.Pay(ent, _minds.GetNumbers(ent.Owner, WGSkrellPower.LastThoughts)?.Water ?? 0f);
        Hear(ent, target, thoughts!);
    }

    /// <summary>Tells the Skrell alone what is left, and makes it feel the end.</summary>
    private void Hear(Entity<WGSkrellThoughtReaderComponent> ent, EntityUid body, WGSkrellLastThoughtsComponent thoughts)
    {
        thoughts.Heard = true;
        if (TryComp<ActorComponent>(ent, out var actor))
        {
            Tell(actor.PlayerSession, Loc.GetString(thoughts.Lines.Count > 0 ? "wg-last-thoughts-header" : "wg-last-thoughts-quiet"));
            foreach (var line in thoughts.Lines)
            {
                var voice = $"wg-last-thoughts-{line.Voice.ToString().ToLowerInvariant()}";
                Tell(actor.PlayerSession, line.Text == null
                    ? Loc.GetString($"{voice}-foreign")
                    : Loc.GetString(voice, ("text", FormattedMessage.EscapeText(line.Text))));
            }

            Tell(actor.PlayerSession, Loc.GetString($"wg-last-thoughts-feel-{thoughts.Feel.ToString().ToLowerInvariant()}"));
        }

        _log.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):player} heard the last thoughts of {ToPrettyString(body):target}, {thoughts.Lines.Count} lines");
        thoughts.Lines.Clear();

        _popup.PopupEntity(Loc.GetString($"wg-last-thoughts-feel-{thoughts.Feel.ToString().ToLowerInvariant()}"), ent, ent, PopupType.LargeCaution);
        _jitter.DoJitter(ent, ent.Comp.PainTime, true, 6f, 4f);
        _stun.TrySlowdown(ent, ent.Comp.PainTime, true);
        _drift.Add(ent, ent.Comp.Drift, WGDriftFlavour.Unmooring);
        _depth.Gain(ent, WGSkrellInsight.LastThoughts);
    }

    private void Tell(ICommonSession session, string line)
    {
        _chat.ChatMessageToOne(ChatChannel.CollectiveMind, FormattedMessage.RemoveMarkupPermissive(line),
            Loc.GetString("wg-last-thoughts-line", ("line", line)), default, false, session.Channel);
    }

    #endregion

    /// <summary>One line spoken aloud, and the players who were near enough to hear it.</summary>
    private readonly record struct Heard(TimeSpan Time, EntityUid Source, WGVoiceKind Voice, string Text,
        ProtoId<LanguagePrototype> Language, HashSet<EntityUid> Hearers);
}
