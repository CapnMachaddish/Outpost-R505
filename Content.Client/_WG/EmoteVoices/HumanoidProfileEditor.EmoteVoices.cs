using Content.Client._WG.EmoteVoices;
using Content.Shared._WG.EmoteVoices;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI;

/// <summary>The Voice card: the message sound, scream, laugh, emote pitch and extra emotes a character uses.</summary>
public sealed partial class HumanoidProfileEditor
{
    private EmoteVoicePicker _emoteVoicePicker = default!;

    /// <summary>The preview sound still playing, stopped when the next one starts.</summary>
    private EntityUid? _emoteVoicePreview;

    private void InitializeEmoteVoices()
    {
        _emoteVoicePicker = new EmoteVoicePicker();
        _emoteVoicePicker.OnVoiceSelected += SetEmoteVoice;
        _emoteVoicePicker.OnPlayPressed += PlayEmoteVoice;
        _emoteVoicePicker.OnMessageSoundSelected += SetMessageSound;
        _emoteVoicePicker.OnMessageSoundPlayPressed += PlayMessageSound;
        _emoteVoicePicker.OnExtrasChanged += SetExtraEmotes;
        _emoteVoicePicker.OnExtraPlayPressed += PlayExtraEmote;
        _emoteVoicePicker.OnPitchChanged += SetEmotePitch;
        EmoteVoiceContainer.AddChild(_emoteVoicePicker);
    }

    /// <summary>Shows the loaded profile's voices; a preview of the previous profile stops.</summary>
    private void UpdateEmoteVoiceControls()
    {
        StopEmoteVoicePreview();
        _emoteVoicePicker.SetVoice(EmoteVoiceRules.Scream, Profile?.ScreamVoice);
        _emoteVoicePicker.SetVoice(EmoteVoiceRules.Laugh, Profile?.LaughVoice);
        _emoteVoicePicker.SetMessageSound(Profile?.MessageSound);
        _emoteVoicePicker.SetExtras(Profile?.ExtraEmotes ?? new List<ProtoId<EmoteVoicePrototype>>(),
            Profile?.EmotePitch ?? EmoteVoiceRules.DefaultPitch);
    }

    private void SetMessageSound(ProtoId<MessageSoundPrototype>? sound)
    {
        if (Profile == null)
            return;

        Profile = Profile.WithMessageSound(sound);
        SetDirty();
        PlayMessageSound();
    }

    /// <summary>Plays what the edited character sounds like when they speak: their pick, or their species' own.</summary>
    private void PlayMessageSound()
    {
        if (Profile == null)
            return;

        StopEmoteVoicePreview();

        var sounds = MessageSoundRules.Resolve(Profile.Species, Profile.MessageSound, _prototypeManager, _entManager.ComponentFactory);
        if (sounds == null || !_prototypeManager.TryIndex(sounds, out var proto))
            return;

        _emoteVoicePreview = _entManager.System<SharedAudioSystem>()
            .PlayGlobal(proto.SaySound, Filter.Local(), false, AudioParams.Default.WithVolume(-2f))?.Entity;
    }

    private void SetEmoteVoice(ProtoId<EmotePrototype> emote, ProtoId<EmoteVoicePrototype>? voice)
    {
        if (Profile == null)
            return;

        if (emote == EmoteVoiceRules.Scream)
            Profile = Profile.WithScreamVoice(voice);
        else if (emote == EmoteVoiceRules.Laugh)
            Profile = Profile.WithLaughVoice(voice);
        else
            return;

        SetDirty();
        PlayEmoteVoice(emote);
    }

    private void SetExtraEmotes(List<ProtoId<EmoteVoicePrototype>> extras)
    {
        if (Profile == null)
            return;

        Profile = Profile.WithExtraEmotes(extras);
        SetDirty();
    }

    private void SetEmotePitch(float pitch)
    {
        if (Profile == null)
            return;

        Profile = Profile.WithEmotePitch(pitch);
        SetDirty();
    }

    /// <summary>Plays an extra emote at the edited character's pitch.</summary>
    private void PlayExtraEmote(ProtoId<EmoteVoicePrototype> id)
    {
        if (Profile == null || !_prototypeManager.TryIndex(id, out var voice) || voice.GetSound(Profile.Sex) is not { } sound)
            return;

        StopEmoteVoicePreview();
        PlayEmotePreview(sound, voice.Params, Profile.EmotePitch);
    }

    private void PlayEmotePreview(SoundSpecifier sound, AudioParams audioParams, float pitch)
    {
        _emoteVoicePreview = _entManager.System<SharedAudioSystem>()
            .PlayGlobal(sound, Filter.Local(), false, audioParams.WithPitchScale(audioParams.Pitch * pitch))?.Entity;
    }

    /// <summary>Plays what the emote sounds like for the edited character: their voice, or their species' own.</summary>
    private void PlayEmoteVoice(ProtoId<EmotePrototype> emote)
    {
        if (Profile == null)
            return;

        var voice = emote == EmoteVoiceRules.Scream ? Profile.ScreamVoice
            : emote == EmoteVoiceRules.Laugh ? Profile.LaughVoice
            : null;

        StopEmoteVoicePreview();

        if (!EmoteVoiceRules.TryGetEmoteSound(Profile.Species, Profile.Sex, emote, voice,
                _prototypeManager, _entManager.ComponentFactory, out var sound, out var audioParams))
            return;

        PlayEmotePreview(sound, audioParams, Profile.EmotePitch);
    }

    private void StopEmoteVoicePreview()
    {
        // The editor can leave the tree while the client shuts down, after its systems are gone.
        if (_emoteVoicePreview == null || !_entManager.TrySystem<SharedAudioSystem>(out var audio))
            return;

        _emoteVoicePreview = audio.Stop(_emoteVoicePreview);
    }
}
