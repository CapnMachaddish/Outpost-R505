using System.Linq;
using Content.Server._EinsteinEngines.Language;
using Content.Shared._DV.TapeRecorder.Components;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._EinsteinEngines.Language.Components;
using Content.Shared._EinsteinEngines.Language.Components.Translators;
using Content.Shared._WG.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Prototypes;

/// <summary>Resolves merged language ids on speakers, translators and tapes loaded from a save.</summary>
public sealed partial class WGLegacyLanguageSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LanguageKnowledgeComponent, ComponentStartup>(OnKnowledgeStartup);
        SubscribeLocalEvent<LanguageSpeakerComponent, ComponentStartup>(OnSpeakerStartup);
        SubscribeLocalEvent<HandheldTranslatorComponent, ComponentStartup>(OnTranslatorStartup);
        SubscribeLocalEvent<IntrinsicTranslatorComponent, ComponentStartup>(OnTranslatorStartup);
        SubscribeLocalEvent<TranslatorImplantComponent, ComponentStartup>(OnTranslatorStartup);
        SubscribeLocalEvent<TapeCassetteComponent, ComponentStartup>(OnTapeStartup);
    }

    private void OnKnowledgeStartup(Entity<LanguageKnowledgeComponent> ent, ref ComponentStartup args)
    {
        Translate(ent.Comp.SpokenLanguages);
        Translate(ent.Comp.UnderstoodLanguages);
    }

    // A saved speaker keeps the lists worked out before the save, and nothing works them out again on load.
    private void OnSpeakerStartup(Entity<LanguageSpeakerComponent> ent, ref ComponentStartup args)
    {
        Translate(ent.Comp.SpokenLanguages);
        Translate(ent.Comp.UnderstoodLanguages);
        ent.Comp.CurrentLanguage = Translate(ent.Comp.CurrentLanguage);
    }

    private void OnTranslatorStartup<T>(Entity<T> ent, ref ComponentStartup args) where T : BaseTranslatorComponent
    {
        Translate(ent.Comp.SpokenLanguages);
        Translate(ent.Comp.UnderstoodLanguages);
        Translate(ent.Comp.RequiredLanguages);
    }

    private void OnTapeStartup(Entity<TapeCassetteComponent> ent, ref ComponentStartup args)
    {
        foreach (var message in ent.Comp.RecordedData.Concat(ent.Comp.Buffer))
        {
            if (message.Language is { } language)
                message.Language = Translate(language);
        }
    }

    private static string Translate(string language)
    {
        return WGLegacyPrototypeIds.Resolve(WGLegacyPrototypeIds.Languages, language);
    }

    /// <summary>Moves a list off merged ids in place, keeping its order and each language once.</summary>
    private static void Translate(List<ProtoId<LanguagePrototype>> languages)
    {
        if (!languages.Any(language => WGLegacyPrototypeIds.Languages.ContainsKey(language.Id)))
            return;

        var resolved = new List<ProtoId<LanguagePrototype>>();
        foreach (var language in languages)
        {
            ProtoId<LanguagePrototype> current = Translate(language.Id);
            if (!resolved.Contains(current))
                resolved.Add(current);
        }

        languages.Clear();
        languages.AddRange(resolved);
    }
}
