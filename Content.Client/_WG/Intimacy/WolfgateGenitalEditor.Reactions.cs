using Content.Shared._WG.CCVar;
using Content.Shared._WG.Intimacy;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Genitals.UI;

public sealed partial class WolfgateGenitalEditor
{
    private Action<ReactionOptions>? _showReactions;

    private void SaveReactions(ReactionOptions options)
    {
        if (!_syncing && ReactionCard.Visible)
            Commit(_profile.WithPhysiology(_profile.Physiology with { Reactions = options.Normalized() }));
    }

    private void WireReactions()
    {
        Choice("expression", o => o.Expression, (o, v) => o with { Expression = v });
        Choice("voice", o => o.Voice, (o, v) => o with { Voice = v });
        Choice("motion", o => o.Motion, (o, v) => o with { Motion = v });
        Choice("style", o => o.Style, (o, v) => o with { Style = v });

        var species = new CheckBox { Name = "SpeciesReaction", Text = Loc.GetString("wg-intimacy-species-reactions") };
        var emotes = new CheckBox { Name = "AutoEmotes", Text = Loc.GetString("wg-intimacy-auto-emotes") };
        ReactionRows.AddChild(species);
        ReactionRows.AddChild(emotes);
        species.OnPressed += _ => SaveReactions(_profile.Physiology.Reactions with { Species = species.Pressed });
        emotes.OnPressed += _ => SaveReactions(_profile.Physiology.Reactions with { Emotes = emotes.Pressed });
        var row = new BoxContainer { SeparationOverride = 8 };
        var slider = new Slider { Name = "PauseAt", MaxValue = 100, Rounded = true, HorizontalExpand = true };
        var label = new Label { MinWidth = 65 };
        row.AddChild(new Label { Text = Loc.GetString("wg-intimacy-pause-at") });
        row.AddChild(slider);
        row.AddChild(label);
        ReactionRows.AddChild(row);
        slider.OnValueChanged += _ => SaveReactions(_profile.Physiology.Reactions with { PauseAt = (int) MathF.Round(slider.Value) });
        _showReactions += options =>
        {
            species.Visible = _cfg.GetCVar(WolfgateCVars.IntimacyReactions) && _cfg.GetCVar(WolfgateCVars.IntimacySpecies);
            emotes.Visible = _cfg.GetCVar(WolfgateCVars.IntimacyReactions);
            species.Pressed = options.Species;
            emotes.Pressed = options.Emotes;
            row.Visible = _cfg.GetCVar(WolfgateCVars.IntimacyContinuity);
            slider.Value = options.PauseAt;
            label.Text = options.PauseAt == 0 ? Loc.GetString("wg-intimacy-disabled") : options.PauseAt.ToString();
        };
    }

    private void Choice<T>(string key, Func<ReactionOptions, T> get, Func<ReactionOptions, T, ReactionOptions> set)
        where T : struct, Enum
    {
        var row = new BoxContainer { SeparationOverride = 8 };
        row.AddChild(new Label { Text = Loc.GetString($"wg-intimacy-choice-{key}"), HorizontalExpand = true });
        var menu = new OptionButton { Name = $"Reaction{key}", MinWidth = 155 };
        var values = Enum.GetValues<T>();
        for (var i = 0; i < values.Length; i++)
            menu.AddItem(Loc.GetString($"wg-intimacy-choice-{key}-{values[i]}"), i);
        row.AddChild(menu);
        ReactionRows.AddChild(row);
        menu.OnItemSelected += args => SaveReactions(set(_profile.Physiology.Reactions, values[args.Id]));
        _showReactions += options =>
        {
            row.Visible = _cfg.GetCVar(WolfgateCVars.IntimacyReactions);
            menu.SelectId(Array.IndexOf(values, get(options)));
        };
    }
}
