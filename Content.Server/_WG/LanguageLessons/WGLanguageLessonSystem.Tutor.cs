using Content.Shared._EinsteinEngines.Language.Components;
using Content.Shared.Humanoid;
using Content.Shared.Verbs;

namespace Content.Server._WG.LanguageLessons;

public sealed partial class WGLanguageLessonSystem
{
    // Offered on everyone with a face, player or not: only a player can say yes. Someone who hides theirs is left out, as
    // what they already understand would give them away.
    private void OnGetTutorVerbs(Entity<WGLanguageTutorComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var pupil = args.Target;
        if (!args.CanInteract || !args.CanAccess || pupil == args.User || !HasComp<HumanoidAppearanceComponent>(pupil)
            || !HasComp<LanguageSpeakerComponent>(pupil) || !_headshot.IsFaceVisible(pupil))
            return;

        var rules = ent.Comp.Rules;
        var category = new VerbCategory("wg-lesson-tutor-verb-category", null);
        foreach (var language in _language.GetSpokenLanguages(ent))
        {
            if (!CanTeach(ent, language, rules))
                continue;

            args.Verbs.Add(new InnateVerb
            {
                Text = _prototypes.Index(language).Name,
                Message = Loc.GetString("wg-lesson-tutor-verb-desc", ("minutes", (int) Math.Ceiling(rules.Length.TotalMinutes * rules.Lessons))),
                Icon = Icon,
                Category = category,
                Act = () => TryRequest(ent, pupil, ent, language, rules),
            });
        }
    }
}
