using System.Linq;
using Content.Server.Nutrition.EntitySystems;
using Content.Server._WG.Scents;
using Content.Shared._Common.Consent;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Intimacy;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Robust.Shared.Network;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Intimacy;

/// <summary>Validates opt-ins, boundaries, actions and timed effects on the server.</summary>
public sealed partial class IntimacySystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private INetConfigurationManager _netConfig = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedGenitalsSystem _genitals = default!;
    [Dependency] private GenitalConsentSystem _consent = default!;
    [Dependency] private GenitalCoverageSystem _coverage = default!;
    [Dependency] private SharedArousalSystem _arousal = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ReproductionSystem _reproduction = default!;

    [Dependency] private FoodSystem _food = default!;
    [Dependency] private SharedJointSystem _joints = default!;
    [Dependency] private IntimacyFluidSystem _fluids = default!;
    [Dependency] private InteractionGearSystem _gear = default!;
    [Dependency] private InteractionDrinkSystem _drinkEffects = default!;
    [Dependency] private WGBodyScentSystem _scents = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>Both players must opt in independently.</summary>
    public static readonly ProtoId<ConsentTogglePrototype> Toggle = "WGIntimacy";

    private readonly Dictionary<EntityUid, Session> _sessions = new();
    private readonly Dictionary<NetUserId, TimeSpan> _openAfter = new();
    private readonly Dictionary<(NetUserId From, NetUserId To), TimeSpan> _contactAfter = new();

    /// <summary>Round blocks. The player in To set them, and only they can lift them.</summary>
    private readonly Dictionary<(NetUserId From, NetUserId To), RoundBlock> _blocked = new();
    private int _lastBlock;
    private readonly Dictionary<EntityUid, TimeSpan> _recoverUntil = new();
    private int _revision;
    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GenitalsComponent, GetVerbsEvent<InteractionVerb>>(OnVerbs);
        SubscribeNetworkEvent<IntimacyRequest>(OnRequest);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEquipment, OnFlag);
        SubscribeLocalEvent<GenitalsComponent, DamageChangedEvent>(OnDamage);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            foreach (var session in _sessions.Values.Distinct().ToArray())
                End(session);

            _openAfter.Clear();
            _contactAfter.Clear();
            _blocked.Clear();
            _recoverUntil.Clear();
        });
        Subs.CVar(_cfg, WolfgateCVars.IntimacyNsfwEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyPositions, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyPhysiology, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyReactions, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacySpecies, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyPairing, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyContinuity, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyClimaxEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyReproductionEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyKnottingEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyFluids, OnFlag);
    }

    private void OnDamage(Entity<GenitalsComponent> body, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.Origin is not { } attacker || attacker == body.Owner)
            return;

        if (_sessions.TryGetValue(body.Owner, out var session))
            End(session);
    }

    private void OnFlag(bool enabled)
    {
        if (enabled)
            return;

        foreach (var session in _sessions.Values.Distinct().ToArray())
            End(session);
    }

    /// <summary>Strict opt-in, adult character, live player and conscious body are all required.</summary>
    public bool Eligible(EntityUid body)
    {
        return OptedIn(body) && !_combat.IsInCombatMode(body) && _blocker.CanConsciouslyPerformAction(body);
    }

    /// <summary>A living adult character whose player opted in, whatever they are doing right now.</summary>
    internal bool OptedIn(EntityUid body)
    {
        return _cfg.GetCVar(WolfgateCVars.IntimacyEnabled) && _genitals.AnatomyEnabled
            && !TerminatingOrDeleted(body) && _genitals.IsAdult(body) && _genitals.IsEligible(body)
            && HasComp<GenitalsComponent>(body) && _mobs.IsAlive(body)
            && _consent.TargetConsents(body) && _consent.HasStrictConsent(body, Toggle);
    }

    private bool CanPair(EntityUid a, EntityUid b)
    {
        return Eligible(a) && (a == b || Eligible(b) && CanTouch(a, b)
            && CanTouch(b, a) && _interaction.InRangeUnobstructed(a, b, 1.5f, popup: false));
    }

    /// <summary>Silk and Lull keep a body from using anything, but not from being part of a scene, or from ending it.</summary>
    private bool CanTouch(EntityUid body, EntityUid partner) => HeldStill(body) || _blocker.CanInteract(body, partner);

    private bool HeldStill(EntityUid body) =>
        HasComp<WGWebbedComponent>(body) || TryComp<WGGlandLulledComponent>(body, out var lull) && lull.Limp;

    private void OnVerbs(Entity<GenitalsComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        var user = args.User;
        var target = ent.Owner;
        if (!args.CanAccess || !args.CanInteract || !CanPair(user, target)
            || !TryComp<ActorComponent>(user, out var a) || !TryComp<ActorComponent>(target, out var b)
            || user != target && !MayContact(a.PlayerSession, b.PlayerSession))
            return;

        // A disabled verb on a busy partner would tell others about their private session.
        var busy = _sessions.ContainsKey(user);
        if (!busy && user != target && _time.CurTime < _openAfter.GetValueOrDefault(a.PlayerSession.UserId))
            return;
        if (!busy && _sessions.ContainsKey(target))
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString(user == target ? "wg-intimacy-self" : "wg-intimacy-verb"),
            Disabled = busy,
            Message = busy ? Loc.GetString("wg-intimacy-verb-busy") : null,
            Act = () => Open(user, target),
        });
    }

    /// <summary>Keep blocks and cooldowns across reconnects and body changes for this round.</summary>
    private bool CanOpen(ICommonSession from, ICommonSession to) =>
        _time.CurTime >= _openAfter.GetValueOrDefault(from.UserId) && MayContact(from, to);

    private bool MayContact(ICommonSession from, ICommonSession to)
    {
        var pair = (from.UserId, to.UserId);
        return !_blocked.ContainsKey(pair) && !_blocked.ContainsKey((to.UserId, from.UserId))
            && _time.CurTime >= _contactAfter.GetValueOrDefault(pair);
    }

    private int Boundaries(ICommonSession player) => player.Channel is { } channel
        ? _netConfig.GetClientCVar(channel, InteractionPreferences.BlockedGroups) : 0;

    /// <summary>Whether this player lets a partner change the pace and strength of what they start.</summary>
    private bool PartnerMayTune(ICommonSession player) => player.Channel is not { } channel
        || _netConfig.GetClientCVar(channel, InteractionPreferences.PartnerTune);

    /// <summary>Whether this participant may change the running action's pace and strength.</summary>
    private bool MayTune(Session s, Participant who) => s.Solo || who == s.Initiator || PartnerMayTune(s.Initiator.Player);

    /// <summary>Greys or frees the partner's buttons at once when the one leading changes their setting.</summary>
    private void SyncPartnerTune(Session s)
    {
        if (s.Phase != IntimacyPhase.Active || s.Solo || PartnerMayTune(s.Initiator.Player) == s.PartnerTunes)
            return;

        s.PartnerTunes = !s.PartnerTunes;
        Refresh(s);
    }

    private void Open(EntityUid user, EntityUid target)
    {
        if (_sessions.ContainsKey(user) || _sessions.ContainsKey(target)
            || !CanPair(user, target) || !TryComp<ActorComponent>(user, out var a)
            || !TryComp<ActorComponent>(target, out var b)
            || user != target && !CanOpen(a.PlayerSession, b.PlayerSession))
        {
            _popup.PopupEntity(Loc.GetString("wg-intimacy-open-failed"), user, user);
            return;
        }

        var session = new Session(new(user, a.PlayerSession), new(target, b.PlayerSession));
        session.First.Boundaries = Boundaries(a.PlayerSession);
        session.Second.Boundaries = Boundaries(b.PlayerSession);
        _sessions[user] = _sessions[target] = session;
        if (!session.Solo)
        {
            _openAfter[a.PlayerSession.UserId] = _time.CurTime + TimeSpan.FromSeconds(15);
            _adminLog.Add(LogType.WGAnatomy, LogImpact.Low,
                $"{a.PlayerSession:actor} opened a private interaction with {b.PlayerSession:target}");
        }

        SetPhase(session, IntimacyPhase.Idle);
    }

    /// <summary>Apply client settings before the next action, even if the last panel snapshot is stale.</summary>
    private bool SyncBoundaries(Session s)
    {
        var first = Boundaries(s.First.Player);
        var second = Boundaries(s.Second.Player);
        if (first == s.First.Boundaries && second == s.Second.Boundaries)
            return false;

        s.First.Boundaries = first;
        s.Second.Boundaries = second;
        ValidateHold(s);
        if (!s.Solo && s.Phase != IntimacyPhase.Idle)
            SetPhase(s, IntimacyPhase.Idle);
        else
            Refresh(s);
        return true;
    }

    private bool Valid(Session s)
    {
        return s.First.Player.AttachedEntity == s.First.Body && s.Second.Player.AttachedEntity == s.Second.Body
            && CanPair(s.First.Body, s.Second.Body);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateDecay();
        var now = _time.CurTime;
        if (_sessions.Count == 0 || now < _nextCheck)
            return;

        _nextCheck = now + TimeSpan.FromSeconds(0.2);
        foreach (var s in _sessions.Values.Distinct().ToArray())
        {
            if (Expired(s) || SyncBoundaries(s))
                continue;

            if (!StillAvailable(s))
            {
                SetPhase(s, IntimacyPhase.Idle);
                continue;
            }

            SyncPartnerTune(s);
            CheckSide(s);
            CheckDenied(s);
            if (!ValidateHold(s))
                HoldChanged(s, "wg-intimacy-hold-lost");

            AnnounceManner(s, now);
            if (TryAutomaticFinish(s, now) || now < s.NextEffect)
                continue;

            s.NextEffect = now + s.Period;
            if (s.Phase == IntimacyPhase.Active && !s.Paused && s.Action is { } action)
            {
                var performed = action.Gain <= 0 && !Reactions || Perform(s, action, now);
                if (FinishSingle(s, now) || !performed)
                    continue;
            }

            if (s.Phase == IntimacyPhase.Idle && now >= s.FadeAfter)
            {
                s.First.Pleasure.Adjust(-200);
                if (!s.Solo)
                    s.Second.Pleasure.Adjust(-200);
            }

            if (s.Phase == IntimacyPhase.Attached && s.HoldingHands && now >= s.NextCue)
            {
                Cue(s, s.First.Body, s.Second.Body, InteractionEffect.Beat);
                s.NextCue = now + TimeSpan.FromSeconds(3);
            }

            if (s.Phase is IntimacyPhase.Idle or IntimacyPhase.Active or IntimacyPhase.Attached)
                Publish(s);
        }
    }

    private void Gain(Participant who, Participant source, int gain, int pleasure)
    {
        if (Recovering(who.Body))
            return;

        if (pleasure > 0)
        {
            var arousal = Comp<GenitalsComponent>(who.Body).Arousal;
            who.Pleasure.Build(gain, arousal, _drinkEffects.Sensitivity(who.Body), pleasure);
        }

        var scaled = who.GainRemainder + gain * Settings(who.Body).Sensitivity;
        who.GainRemainder = scaled % 100;
        if (scaled >= 100)
            _arousal.TryAdjustArousal((who.Body, null), scaled / 100, Toggle, source.Body);
    }

    private TimeSpan _nextDecay;

    /// <summary>Distribute whole points across each minute, without rounding low rates down to zero.</summary>
    private void UpdateDecay()
    {
        var now = _time.CurTime;
        if (now < _nextDecay || !_cfg.GetCVar(WolfgateCVars.IntimacyPhysiology)
            || !_cfg.GetCVar(WolfgateCVars.IntimacyEnabled) || !_genitals.AnatomyEnabled)
            return;

        var second = now.Seconds;
        _nextDecay = TimeSpan.FromSeconds(Math.Floor(now.TotalSeconds) + 1);
        var query = EntityQueryEnumerator<GenitalsComponent, ActorComponent>();
        while (query.MoveNext(out var uid, out var anatomy, out _))
        {
            if (anatomy.Arousal == 0 || anatomy.SourceProfile == null
                || _sessions.TryGetValue(uid, out var session) && session.Phase != IntimacyPhase.Idle)
                continue;

            var rate = anatomy.SourceProfile.Physiology.Normalized().DecayPerMinute;
            if ((second + 1) * rate / 60 != second * rate / 60 && Eligible(uid))
                _arousal.SetArousal((uid, anatomy), (byte) (anatomy.Arousal - 1));
        }
    }
}
