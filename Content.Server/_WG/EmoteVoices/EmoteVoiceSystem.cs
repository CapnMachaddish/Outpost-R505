using Content.Server.Polymorph.Components;
using Content.Server.Speech.EntitySystems;
using Content.Shared._Shitmed.Humanoid.Events;
using Content.Shared._WG.EmoteVoices;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Cloning;
using Content.Shared.Humanoid;
using Content.Shared.Polymorph;
using Content.Shared.Speech;
using Content.Shared.Speech.Components;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Server._WG.EmoteVoices;

/// <summary>Gives characters the scream, laugh, extra emotes and emote pitch chosen in the creator.</summary>
/// <remarks>
/// The voices go into the entity's loaded emote sounds, so every emote sound path (scream action, muffled emotes)
/// plays them, while zombies and cluwnes still override them with their own sets.
/// </remarks>
public sealed partial class EmoteVoiceSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private VocalSystem _vocal = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VocalComponent, ProfileLoadFinishedEvent>(OnProfileLoadFinished);
        // VocalSystem reloads the species' sounds on both, so the voices go back on after it.
        SubscribeLocalEvent<EmoteVoiceComponent, MapInitEvent>(OnMapInit, after: [typeof(VocalSystem)]);
        SubscribeLocalEvent<EmoteVoiceComponent, SexChangedEvent>(OnSexChanged, after: [typeof(VocalSystem)]);
        SubscribeLocalEvent<EmoteVoiceComponent, CloningEvent>(OnCloning);
        SubscribeLocalEvent<SpeechComponent, CloningEvent>(OnSpeechCloning);
        SubscribeLocalEvent<EmoteVoiceComponent, PolymorphedEvent>(OnPolymorphed);
    }

    /// <summary>Every profile load sets the voices, so a profile without any gives back the species' own.</summary>
    private void OnProfileLoadFinished(Entity<VocalComponent> ent, ref ProfileLoadFinishedEvent args)
    {
        if (args.Profile is not { } profile)
            return;

        SetVoices(ent, EmoteVoiceRules.Chosen(profile), profile.EmotePitch);

        if (TryComp<SpeechComponent>(ent, out var speech))
            speech.SpeechSounds = MessageSoundRules.Resolve(profile.Species, profile.MessageSound, _proto, EntityManager.ComponentFactory);
    }

    private void OnMapInit(Entity<EmoteVoiceComponent> ent, ref MapInitEvent args)
    {
        Refresh(ent);
    }

    private void OnSexChanged(Entity<EmoteVoiceComponent> ent, ref SexChangedEvent args)
    {
        Refresh(ent);
    }

    /// <summary>A clone grows from the same template, so it keeps the voices.</summary>
    private void OnCloning(Entity<EmoteVoiceComponent> ent, ref CloningEvent args)
    {
        SetVoices(args.Target, ent.Comp.Voices, ent.Comp.Pitch);
    }

    /// <summary>A clone keeps the message sound too.</summary>
    private void OnSpeechCloning(Entity<SpeechComponent> ent, ref CloningEvent args)
    {
        if (TryComp<SpeechComponent>(args.Target, out var target))
            target.SpeechSounds = ent.Comp.SpeechSounds;
    }

    /// <summary>A transformation that keeps the person's appearance keeps their voices too.</summary>
    private void OnPolymorphed(Entity<EmoteVoiceComponent> ent, ref PolymorphedEvent args)
    {
        if (args.IsRevert
            || !TryComp<PolymorphedEntityComponent>(args.NewEntity, out var polymorphed)
            || !polymorphed.Configuration.TransferHumanoidAppearance)
            return;

        SetVoices(args.NewEntity, ent.Comp.Voices, ent.Comp.Pitch);
    }

    /// <summary>A copy of the chosen voices, or null if the entity has none.</summary>
    public List<ProtoId<EmoteVoicePrototype>>? GetVoices(EntityUid uid)
    {
        return TryComp<EmoteVoiceComponent>(uid, out var comp) ? new List<ProtoId<EmoteVoicePrototype>>(comp.Voices) : null;
    }

    /// <summary>The entity's emote pitch.</summary>
    public float GetPitch(EntityUid uid)
    {
        return CompOrNull<EmoteVoiceComponent>(uid)?.Pitch ?? EmoteVoiceRules.DefaultPitch;
    }

    /// <summary>Audio params at the entity's emote pitch.</summary>
    public AudioParams AtPitch(EntityUid uid, AudioParams audioParams)
    {
        return audioParams.WithPitchScale(audioParams.Pitch * GetPitch(uid));
    }

    /// <summary>
    /// The params an emote plays with at the entity's pitch, for a sound set that isn't its own; its own set is
    /// pitched already.
    /// </summary>
    public AudioParams AtPitch(EntityUid uid, EmoteSoundsPrototype sounds, string emote)
    {
        var sound = sounds.Sounds.GetValueOrDefault(emote) ?? sounds.FallbackSound;
        return AtPitch(uid, sounds.GeneralParams ?? sound?.Params ?? AudioParams.Default);
    }

    /// <summary>Replaces the entity's chosen voices and pitch; none at the usual pitch gives back the species' own sounds.</summary>
    public void SetVoices(EntityUid uid,
        IEnumerable<ProtoId<EmoteVoicePrototype>> voices,
        float pitch = EmoteVoiceRules.DefaultPitch)
    {
        var list = new List<ProtoId<EmoteVoicePrototype>>(voices);
        TakeBackEmotes(uid);
        if (list.Count == 0 && pitch.Equals(EmoteVoiceRules.DefaultPitch))
        {
            if (!RemComp<EmoteVoiceComponent>(uid))
                return;
        }
        else
        {
            var comp = EnsureComp<EmoteVoiceComponent>(uid);
            comp.Voices = list;
            comp.Pitch = pitch;
            GrantEmotes((uid, comp));
        }

        Refresh(uid);
    }

    /// <summary>Lets the entity use the emotes of its extra voices, by word and in the emote menu.</summary>
    private void GrantEmotes(Entity<EmoteVoiceComponent> ent)
    {
        if (!TryComp<SpeechComponent>(ent, out var speech))
            return;

        foreach (var id in ent.Comp.Voices)
        {
            if (!_proto.TryIndex(id, out var voice)
                || !EmoteVoiceRules.IsExtra(voice)
                || speech.AllowedEmotes.Contains(voice.Emote))
                continue;

            speech.AllowedEmotes.Add(voice.Emote);
            ent.Comp.Granted.Add(voice.Emote);
        }

        if (ent.Comp.Granted.Count > 0)
            Dirty(ent, speech);
    }

    private void TakeBackEmotes(EntityUid uid)
    {
        if (!TryComp<EmoteVoiceComponent>(uid, out var comp) || comp.Granted.Count == 0)
            return;

        if (TryComp<SpeechComponent>(uid, out var speech))
        {
            foreach (var emote in comp.Granted)
            {
                speech.AllowedEmotes.Remove(emote);
            }

            Dirty(uid, speech);
        }

        comp.Granted.Clear();
    }

    /// <summary>Reloads the species' emote sounds, then lays the chosen voices over them.</summary>
    private void Refresh(EntityUid uid)
    {
        // Before map init VocalSystem has loaded nothing yet; OnMapInit runs once it has.
        if (LifeStage(uid) < EntityLifeStage.MapInitialized || !TryComp<VocalComponent>(uid, out var vocal))
            return;

        _vocal.ReloadSounds((uid, vocal));

        if (TryComp<EmoteVoiceComponent>(uid, out var voices) && vocal.EmoteSounds is { } species)
        {
            var sex = CompOrNull<HumanoidAppearanceComponent>(uid)?.Sex ?? Sex.Unsexed;
            vocal.EmoteSounds = WithVoices(species, voices.Voices, sex, voices.Pitch);
        }

        Dirty(uid, vocal);
    }

    /// <summary>A copy of a species' emote sounds with each voice in place of its emote's sound.</summary>
    private EmoteSoundsPrototype WithVoices(EmoteSoundsPrototype species,
        List<ProtoId<EmoteVoicePrototype>> voices,
        Sex sex,
        float pitch)
    {
        // Every sound is copied, never shared with the prototype. The species' general params move onto its own
        // sounds, so they never reach a chosen voice.
        var general = species.GeneralParams;
        var voiced = _serialization.CreateCopy(species, notNullableOverride: true);
        voiced.GeneralParams = null;
        voiced.FallbackSound = species.FallbackSound is { } fallback ? CopySound(fallback, general, pitch) : null;
        voiced.Sounds = new Dictionary<string, SoundSpecifier>();
        foreach (var (emote, sound) in species.Sounds)
        {
            voiced.Sounds[emote] = CopySound(sound, general, pitch);
        }

        foreach (var id in voices)
        {
            if (!_proto.TryIndex(id, out var voice))
                continue;

            if (voice.GetSound(sex) is { } sound)
                voiced.Sounds[voice.Emote] = CopySound(sound, voice.Params, pitch);
            else
                voiced.Sounds.Remove(voice.Emote);
        }

        return voiced;
    }

    /// <summary>A new specifier for the same sound; SoundSpecifier is copied by reference, so CreateCopy would share it.</summary>
    private static SoundSpecifier CopySound(SoundSpecifier sound, AudioParams? audioParams, float pitch)
    {
        var set = audioParams ?? sound.Params;
        set = set.WithPitchScale(set.Pitch * pitch);
        return sound switch
        {
            SoundPathSpecifier path => new SoundPathSpecifier(path.Path, set),
            SoundCollectionSpecifier { Collection: { } collection } => new SoundCollectionSpecifier(collection, set),
            _ => sound,
        };
    }
}
