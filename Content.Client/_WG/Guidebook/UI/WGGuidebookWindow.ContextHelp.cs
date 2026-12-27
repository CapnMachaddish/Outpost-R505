using System.Linq;
using Content.Client._WG.Guidebook.Settings;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Shared._WG.Guidebook;
using Content.Shared.Guidebook;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    /// <summary>The checklist the home page shows new players.</summary>
    public static readonly ProtoId<WGGuideChecklistPrototype> StartHereChecklist = "WGStartHere";

    private WGGuideChecklist? _checklist;

    /// <summary>The start-here list on the home page, or null if its prototype is missing.</summary>
    public WGGuideChecklist? Checklist => _checklist;

    partial void InitContextHelp()
    {
        if (!_proto.HasIndex(StartHereChecklist))
            return;

        _checklist = new WGGuideChecklist { Visible = false };
        _checklist.PageRequested += id => Navigate(id);
        _checklist.Dismissed += () =>
        {
            _settingsCfg.SetCVar(WGGuidebookSettingsCVars.ChecklistDismissed, true);
            _settingsCfg.SaveToFile();
            RefreshChecklist();
        };
        HomeTop.AddChild(_checklist);

        PageShown += OnChecklistPageShown;
        HomeShown += RefreshChecklist;
        WindowOpened += RefreshChecklist;
    }

    /// <summary>
    /// Fills the start-here list and shows it while the player is new, has pages left to read and hasn't hidden it.
    /// </summary>
    public void RefreshChecklist()
    {
        if (_checklist == null || !_proto.TryIndex(StartHereChecklist, out var checklist))
            return;

        var read = WGGuideSettings.ParseList(_settingsCfg.GetCVar(WGGuidebookSettingsCVars.ChecklistRead)).ToHashSet();
        var left = checklist.Entries.Any(id => _proto.HasIndex(id) && !read.Contains(id.Id));
        var show = left
                   && !_settingsCfg.GetCVar(WGGuidebookSettingsCVars.ChecklistDismissed)
                   && UserInterfaceManager.GetUIController<GuidebookUIController>().WGIsNewPlayer();

        _checklist.Visible = show;
        if (show)
            _checklist.SetChecklist(checklist, read, _proto);
    }

    private void OnChecklistPageShown(GuideEntry entry, WGGuidePage page, string? anchor)
    {
        if (!_proto.TryIndex(StartHereChecklist, out var checklist) ||
            !checklist.Entries.Contains(new ProtoId<GuideEntryPrototype>(entry.Id)))
        {
            return;
        }

        var read = WGGuideSettings.ParseList(_settingsCfg.GetCVar(WGGuidebookSettingsCVars.ChecklistRead));
        if (read.Contains(entry.Id))
            return;

        read.Add(entry.Id);
        _settingsCfg.SetCVar(WGGuidebookSettingsCVars.ChecklistRead, WGGuideSettings.FormatList(read));
    }
}
