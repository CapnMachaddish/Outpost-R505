using System.Linq;
using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.Wolfden.Panel;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Wolfden.Panel.Tabs;

/// <summary>What can't be taken back: taking everybody out, putting an older file in force, and deleting a zone.</summary>
public sealed class WGDenDangerTab : WGDenZoneTab
{
    private readonly BoxContainer _files = WGPlayerPanelParts.Stack(4);
    private readonly RichTextLabel _here = WGPlayerPanelParts.Rich(string.Empty);

    /// <summary>The file that counted as the files were last listed. Null while they aren't shown.</summary>
    private string? _filesOf;

    /// <summary>The file that is listed as the one in use, for tests.</summary>
    public string? Used { get; private set; }

    public WGDenDangerTab(WGDenPanelDesk desk) : base(desk, "wg-den-panel-tab-danger")
    {
        var empty = WGDenPanelDesk.Block("wg-den-panel-empty", desk.Button("wg-den-panel-empty", "person-walking-arrow-right", WGDenPanelAction.Empty, () => Wish(WGDenPanelAction.Empty), "wg-den-panel-empty-warning",
            blocked: () => Zone.Kind == WGDenZoneKind.Hub || Zone.State != WGDenZoneState.Awake ? Loc.GetString("wg-den-panel-empty-refused")
                : Zone.People == 0 ? Loc.GetString("wg-den-panel-nobody-there") : null));
        empty.AddChild(_here);
        empty.AddChild(WGDenPanelDesk.Note("wg-den-panel-empty-help"));

        var older = WGDenPanelDesk.Block("wg-den-panel-older", WGDenPanelDesk.Plain("wg-den-panel-show-files", "file-lines", () => desk.Send(new WGDenPanelFilesRequest(Zone.Id))));
        older.AddChild(WGDenPanelDesk.Note("wg-den-panel-older-help"));
        older.AddChild(_files);

        var delete = WGDenPanelDesk.Block("wg-den-panel-delete", desk.Button("wg-den-panel-delete", "trash", WGDenPanelAction.Delete, () => Wish(WGDenPanelAction.Delete), "wg-den-panel-delete-warning", blocked: () =>
            Zone.Kind == WGDenZoneKind.Hub ? Loc.GetString("wg-den-panel-delete-hub") : Zone.People > 0 ? Loc.GetString("wg-den-board-delete-refused") : null));
        delete.AddChild(WGDenPanelDesk.Note("wg-den-panel-delete-help"));
        Body.AddChild(empty);
        Body.AddChild(older);
        Body.AddChild(delete);
    }

    protected override void Cleared()
    {
        _files.RemoveAllChildren();
        _filesOf = Used = null;
    }

    protected override void Show(WGDenZoneDetail zone)
    {
        WGPlayerPanelParts.SetRich(_here, Loc.GetString("wg-den-panel-there", ("people", WGDenPanelText.People(zone.Players, zone.People))));

        // Another file counts now: the zone was saved, or went back to an older one.
        if (_filesOf == null || _filesOf == zone.File)
            return;

        _filesOf = zone.File;
        Desk.Send(new WGDenPanelFilesRequest(zone.Id));
    }

    /// <summary>Lists the files the zone could go back to, the newest first.</summary>
    public void ShowFiles(WGDenPanelFilesMessage files)
    {
        if (files.Zone != Zone.Id)
            return;

        _filesOf = Used = files.Used;
        _files.RemoveAllChildren();
        if (files.Files.Count == 0)
            _files.AddChild(WGDenPanelDesk.Note("wg-den-panel-no-files"));
        foreach (var file in Enumerable.Reverse(files.Files))
        {
            if (file == files.Used)
            {
                _files.AddChild(WGDenPanelDesk.Entry(Loc.GetString("wg-den-panel-file-used", ("file", file))));
                continue;
            }

            _files.AddChild(WGDenPanelDesk.Entry(file, Desk.Button("wg-den-panel-rewind", "clock-rotate-left", WGDenPanelAction.Rewind, () =>
            {
                var wish = Wish(WGDenPanelAction.Rewind);
                wish.Text = file;
                return wish;
            }, "wg-den-panel-rewind-warning", blocked: () => Zone.State == WGDenZoneState.Asleep ? null : Loc.GetString("wg-den-panel-rewind-refused"))));
        }

        Desk.Regate();
    }
}
