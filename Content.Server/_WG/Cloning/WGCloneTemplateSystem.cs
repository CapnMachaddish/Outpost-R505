using Content.Server._WG.BodyRig;
using Content.Server._WG.EmoteVoices;
using Content.Server._WG.Genitals;
using Content.Server._WG.InnateOrgans;
using Content.Server._WG.RaceSlime;
using Content.Server._WG.Voice;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Voice;
using Content.Shared.Speech;

namespace Content.Server._WG.Cloning;

/// <summary>Stores Wolfgate's per-character data at scan time and restores it on the clone.</summary>
public sealed partial class WGCloneTemplateSystem : EntitySystem
{
    [Dependency] private BodyRigSystem _bodyRig = default!;
    [Dependency] private EmoteVoiceSystem _emoteVoice = default!;
    [Dependency] private GenitalOrganSystem _genitals = default!;
    [Dependency] private InnateOrganSystem _innateOrgans = default!;

    /// <summary>Reads the template off a body being scanned.</summary>
    public WGCloneTemplate Capture(EntityUid body)
    {
        var template = new WGCloneTemplate
        {
            EmoteVoices = _emoteVoice.GetVoices(body),
            EmotePitch = _emoteVoice.GetPitch(body),
            Body = _bodyRig.BodyOf(body),
            InnateOrgans = _innateOrgans.GetPicks(body),
            OwnHeight = CompOrNull<WGReshapeComponent>(body)?.OwnHeight,
        };

        if (TryComp<SpeechVoiceComponent>(body, out var voice))
            template.Voice = voice.Voice.Clone();

        if (TryComp<SpeechComponent>(body, out var speech))
        {
            template.HasSpeech = true;
            template.SpeechSounds = speech.SpeechSounds;
        }

        if (TryComp<GenitalsComponent>(body, out var genitals))
        {
            template.HasGenitals = true;
            template.Genitals = genitals.SourceProfile;
        }

        return template;
    }

    /// <summary>Gives a clone whose appearance is already set its limbs, before its traits.</summary>
    public void ApplyBody(EntityUid clone, WGCloneTemplate template)
    {
        _bodyRig.FitStored(clone, template.Body);
        if (TryComp<WGReshapeComponent>(clone, out var reshape))
            reshape.OwnHeight = template.OwnHeight;
    }

    /// <summary>Applies a template to a clone whose appearance is already set.</summary>
    public void Apply(EntityUid clone, WGCloneTemplate template)
    {
        if (template.EmoteVoices != null)
            _emoteVoice.SetVoices(clone, template.EmoteVoices, template.EmotePitch);

        if (template.HasSpeech && TryComp<SpeechComponent>(clone, out var speech))
            speech.SpeechSounds = template.SpeechSounds;

        if (template.Voice != null)
        {
            var voice = EnsureComp<SpeechVoiceComponent>(clone);
            voice.Voice = template.Voice.Clone();
            Dirty(clone, voice);
        }

        if (template.HasGenitals)
            _genitals.ApplyCloneTemplate(clone, template.Genitals);

        if (template.InnateOrgans != null)
            _innateOrgans.SetPicks(clone, template.InnateOrgans);
    }
}
