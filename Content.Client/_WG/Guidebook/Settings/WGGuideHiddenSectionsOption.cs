using System.Linq;
using Content.Client.Options.UI;
using Content.Shared._WG.Guidebook;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.Settings;

/// <summary>
/// The hidden sections setting on an options tab: one checkbox per top-level section, ticked while the section shows
/// in the contents, saved with the tab's Apply button.
/// </summary>
public sealed class WGGuideHiddenSectionsOption : BaseOption
{
    private readonly IConfigurationManager _cfg;
    private readonly List<(string Id, CheckBox Box)> _boxes = new();

    public WGGuideHiddenSectionsOption(
        OptionsTabControlRow controller,
        IConfigurationManager cfg,
        IPrototypeManager prototypes,
        BoxContainer container,
        IEnumerable<ProtoId<GuideEntryPrototype>> sections)
        : base(controller)
    {
        _cfg = cfg;
        container.RemoveAllChildren();
        foreach (var section in sections)
        {
            var name = prototypes.TryIndex(section, out var entry) ? Loc.GetString(entry.Name) : section.Id;
            var box = new CheckBox { Text = name, Pressed = true };
            box.OnToggled += _ => ValueChanged();
            container.AddChild(box);
            _boxes.Add((section.Id, box));
        }
    }

    public override void LoadValue()
    {
        var hidden = Saved();
        foreach (var (id, box) in _boxes)
        {
            box.Pressed = !hidden.Contains(id);
        }
    }

    public override void SaveValue()
    {
        // Sections this tab doesn't list, such as ones a layout added since, keep their saved state.
        var listed = _boxes.Select(b => b.Id).ToHashSet();
        var hidden = WGGuideSettings.ParseList(_cfg.GetCVar(WGGuidebookSettingsCVars.HiddenSections))
            .Where(id => !listed.Contains(id))
            .Concat(Shown(false))
            .ToList();
        _cfg.SetCVar(WGGuidebookSettingsCVars.HiddenSections, WGGuideSettings.FormatList(hidden));
    }

    public override void ResetToDefault()
    {
        foreach (var (_, box) in _boxes)
        {
            box.Pressed = true;
        }
    }

    public override bool IsModified()
    {
        return !Saved().SetEquals(Shown(false));
    }

    public override bool IsModifiedFromDefault()
    {
        return Shown(false).Any();
    }

    private HashSet<string> Saved()
    {
        return WGGuideSettings.ParseHidden(_cfg.GetCVar(WGGuidebookSettingsCVars.HiddenSections), _boxes.Select(b => b.Id));
    }

    private IEnumerable<string> Shown(bool shown)
    {
        return _boxes.Where(b => b.Box.Pressed == shown).Select(b => b.Id);
    }
}
