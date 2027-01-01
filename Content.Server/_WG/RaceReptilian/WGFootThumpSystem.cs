using Content.Shared._EinsteinEngines.Language.Components;
using Content.Shared._EinsteinEngines.Language.Events;
using Content.Shared._WG.RaceReptilian;
using Content.Shared.Humanoid;

namespace Content.Server._WG.RaceReptilian;

/// <summary>Lets people of other species thump out tail talk with a foot for as long as they understand Draconic.</summary>
public sealed partial class WGFootThumpSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LanguageSpeakerComponent, LanguagesUpdateEvent>(OnLanguages);
    }

    private void OnLanguages(Entity<LanguageSpeakerComponent> ent, ref LanguagesUpdateEvent args)
    {
        if (!HasComp<HumanoidAppearanceComponent>(ent) || TerminatingOrDeleted(ent))
            return;

        if (TryComp<WGTailTalkComponent>(ent, out var talk))
        {
            if (talk.Foot && !ent.Comp.UnderstoodLanguages.Contains(talk.Language))
                RemComp(ent, talk);

            return;
        }

        talk = Factory.GetComponent<WGTailTalkComponent>();
        if (!ent.Comp.UnderstoodLanguages.Contains(talk.Language))
            return;

        talk.Foot = true;
        talk.Action = "WGActionFootThump";
        talk.Emote = "WGFootThump";
        AddComp(ent, talk);
    }
}
