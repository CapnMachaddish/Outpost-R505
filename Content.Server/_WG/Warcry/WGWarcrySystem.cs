using System.Linq;
using Content.Server._Mono.Company;
using Content.Server._WG.Voice;
using Content.Server.Chat.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RMCCore.Aura;
using Content.Shared._WG.Warcry;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Content.Shared.Speech.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Warcry;

/// <summary>Gives a faction's members its warcry, and rallies their side in earshot when one is raised.</summary>
public sealed partial class WGWarcrySystem : EntitySystem
{
    /// <summary>The key the cry's pain suppression is held under.</summary>
    private const string PainKey = "WGWarcry";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PainSystem _pain = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedAuraSystem _aura = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private readonly HashSet<Entity<CompanyComponent>> _inEarshot = new();
    private TimeSpan _nextSweep;

    /// <summary>The body shouting its cry's line right now, so the line is said without a voice.</summary>
    private EntityUid? _shouting;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawn, after: [typeof(CompanySystem)]);
        SubscribeLocalEvent<WGWarcryComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGWarcryComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGWarcryComponent, WGWarcryActionEvent>(OnCry);
        SubscribeLocalEvent<WGWarcryComponent, SpeechVoiceSilenceEvent>(OnVoiceSilence);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextSweep)
            return;

        _nextSweep = now + TimeSpan.FromSeconds(1);
        var query = EntityQueryEnumerator<WGRalliedComponent>();
        while (query.MoveNext(out var uid, out var rallied))
        {
            if (!rallied.Faded && now >= rallied.Until)
            {
                rallied.Faded = true;
                _popup.PopupEntity(Loc.GetString("wg-warcry-faded"), uid, uid);
            }

            if (now >= rallied.RestUntil)
                RemCompDeferred<WGRalliedComponent>(uid);
        }
    }

    private void OnSpawn(PlayerSpawnCompleteEvent args)
    {
        Grant(args.Mob);
    }

    private void OnMapInit(Entity<WGWarcryComponent> ent, ref MapInitEvent args)
    {
        if (_proto.TryIndex(ent.Comp.Warcry, out var cry))
            _actions.AddAction(ent, ref ent.Comp.ActionEntity, cry.Action);
    }

    private void OnShutdown(Entity<WGWarcryComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnCry(Entity<WGWarcryComponent> ent, ref WGWarcryActionEvent args)
    {
        if (args.Handled || !_proto.TryIndex(ent.Comp.Warcry, out var cry))
            return;

        if (!_blocker.CanSpeak(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-warcry-cannot"), ent, ent);
            return;
        }

        args.Handled = true;
        Cry(ent, cry);
    }

    private void OnVoiceSilence(Entity<WGWarcryComponent> ent, ref SpeechVoiceSilenceEvent args)
    {
        if (_shouting == ent.Owner)
            args.Silent = true;
    }

    /// <summary>Gives a body its company's warcry, if its company has one. Returns whether it has one now.</summary>
    public bool Grant(EntityUid mob)
    {
        if (!TryComp<CompanyComponent>(mob, out var company))
            return false;

        var cry = _proto.EnumeratePrototypes<WGWarcryPrototype>()
            .FirstOrDefault(c => c.Criers.Contains(company.CompanyName));
        if (cry == null)
            return false;

        if (HasComp<WGWarcryComponent>(mob))
            return true;

        var comp = new WGWarcryComponent { Warcry = cry.ID };
        AddComp(mob, comp);
        return true;
    }

    /// <summary>Raises the cry from a body and rallies its side in earshot. Returns how many answered.</summary>
    public int Cry(EntityUid crier, WGWarcryPrototype cry)
    {
        if (Voice(crier, cry) is { } voice)
            _audio.PlayPvs(voice.Sound, crier, voice.Params);

        if (cry.Shouts.Count > 0)
        {
            // The cry is the line's sound, so the message sound is held back too.
            if (TryComp<SpeechComponent>(crier, out var speech))
                speech.LastTimeSoundPlayed = _timing.CurTime;

            _shouting = crier;
            try
            {
                _chat.TrySendInGameICMessage(crier, Loc.GetString(_random.Pick(cry.Shouts)), InGameICChatType.Speak,
                    ChatTransmitRange.Normal, checkRadioPrefix: false);
            }
            finally
            {
                _shouting = null;
            }
        }

        _inEarshot.Clear();
        _lookup.GetEntitiesInRange(Transform(crier).Coordinates, cry.Range, _inEarshot);
        var answered = 0;
        foreach (var (uid, company) in _inEarshot)
        {
            if (cry.Rallies.Contains(company.CompanyName) && Rally(uid, cry))
                answered++;
        }

        if (answered == 0)
            _popup.PopupEntity(Loc.GetString("wg-warcry-unanswered"), crier, crier);

        return answered;
    }

    /// <summary>Makes one body endure unless it is down or still resting. Returns whether it answered.</summary>
    public bool Rally(EntityUid target, WGWarcryPrototype cry)
    {
        if (_mobState.IsIncapacitated(target))
            return false;

        var now = _timing.CurTime;
        if (TryComp<WGRalliedComponent>(target, out var rallied) && now < rallied.RestUntil)
            return false;

        rallied = EnsureComp<WGRalliedComponent>(target);
        rallied.Until = now + TimeSpan.FromSeconds(cry.Duration);
        rallied.RestUntil = now + TimeSpan.FromSeconds(MathF.Max(cry.Rest, cry.Duration));
        rallied.StaminaCoefficient = cry.StaminaCoefficient;
        rallied.Faded = false;
        Dirty(target, rallied);

        if (TryComp<PainComponent>(target, out var pain))
            _pain.SuppressPain((target, pain), PainKey, cry.PainSuppression, TimeSpan.FromSeconds(cry.Duration));

        _aura.GiveAura(target, cry.AuraColor, TimeSpan.FromSeconds(cry.Duration));
        _popup.PopupEntity(Loc.GetString("wg-warcry-rallied"), target, target, PopupType.Medium);
        return true;
    }

    /// <summary>What a body cries with: the cry's voice for its scream, else its own scream, else the cry's sound.</summary>
    public (SoundSpecifier Sound, AudioParams Params)? Voice(EntityUid crier, WGWarcryPrototype cry)
    {
        var reach = cry.Range * 2f;
        if (TryComp<VocalComponent>(crier, out var vocal) && vocal.EmoteSounds is { } sounds)
        {
            if (!sounds.Sounds.TryGetValue(vocal.ScreamId, out var scream))
                scream = sounds.FallbackSound;

            if (scream != null)
            {
                // A deep or high scream, like a dwarf's, makes a deep or high cry.
                var param = sounds.GeneralParams ?? scream.Params;
                var key = scream switch
                {
                    SoundCollectionSpecifier { Collection: { } collection } => collection.ToString(),
                    SoundPathSpecifier path => path.Path.ToString(),
                    _ => null,
                };

                if (key != null && cry.Voices.FirstOrDefault(v => v.Screams.Contains(key)) is { } voice)
                {
                    var female = FemaleVoice(crier);
                    var sound = female ? voice.Female ?? voice.Sound : voice.Sound;
                    return (sound, sound.Params.WithPitchScale(sound.Params.Pitch * param.Pitch)
                        .WithVolume(4f)
                        .WithMaxDistance(reach));
                }

                return (scream, param.WithPitchScale(param.Pitch * cry.ScreamPitch)
                    .WithVolume(param.Volume + 4f)
                    .WithMaxDistance(reach));
            }
        }

        return cry.Sound is { } any ? (any, AudioParams.Default.WithVolume(4f).WithMaxDistance(reach)) : null;
    }

    /// <summary>Whether a body cries in the female voice: by its sex, or by its pronouns when it has no sex, as an IPC.</summary>
    public bool FemaleVoice(EntityUid crier)
    {
        if (!TryComp<HumanoidAppearanceComponent>(crier, out var humanoid))
            return false;

        return humanoid.Sex == Sex.Female || humanoid.Sex == Sex.Unsexed && humanoid.Gender == Gender.Female;
    }
}
