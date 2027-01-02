using System.IO;
using System.Linq;
using Content.Server.EUI;
using Content.Shared._WG.Wolfden.Panel;
using Content.Shared.Administration;
using Content.Shared.Eui;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Server._WG.Wolfden.Panel;

/// <summary>
/// The server's half of one admin's Wolfden panel: the page and the zone that are open, and what was sent of them. Everything
/// goes in messages, which arrive in order, and only when it has changed. Nothing is sent for a page that isn't shown.
/// </summary>
public sealed partial class WGDenPanelEui : BaseEui
{
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IRobustSerializer _serializer = default!;

    private readonly WGDenPanelSystem _panels;
    private readonly Sent<Guid, WGDenZoneRow> _zones = new();
    private readonly Sent<NetUserId, WGDenPersonRow> _people = new();
    private (bool Enabled, AdminFlags Flags)? _sentSetup;
    private byte[] _sentZone = Array.Empty<byte>();
    private byte[] _sentServer = Array.Empty<byte>();
    private WGDenLoadRow? _sentLoad;
    private NetEntity? _shelves;

    /// <summary>How many plans were asked for. An older one that is late would take the place of the newer.</summary>
    private int _plans;
    private bool _closed;

    public WGDenPanelPage Page { get; private set; }

    /// <summary>The zone that is open.</summary>
    public Guid? Zone { get; private set; }

    /// <summary>How the last action went, for tests.</summary>
    public WGDenPanelAnswer? LastAnswer { get; private set; }

    public WGDenPanelEui(WGDenPanelSystem panels)
    {
        IoCManager.InjectDependencies(this);
        _panels = panels;
    }

    public override void Opened()
    {
        base.Opened();
        _panels.PanelOpened(this);
    }

    public override void Closed()
    {
        base.Closed();
        _closed = true;
        _panels.PanelClosed(this);
    }

    /// <summary>Brings the window to the front on a page, and opens a zone if one is named.</summary>
    public void Show(WGDenPanelPage page, Guid? zone)
    {
        Page = page;
        if (zone != null)
            Open(zone);

        SendMessage(new WGDenPanelShowMessage(page));
        Refresh();
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (_closed)
            return;

        if (!_panels.Flags(Player).HasFlag(WGDenPanelPermissions.Base))
        {
            Close();
            return;
        }

        switch (msg)
        {
            case WGDenPanelPageMessage page when Enum.IsDefined(page.Page):
                Page = page.Page;
                Refresh();
                break;
            case WGDenPanelSelectMessage select:
                Open(select.Zone);
                Refresh();
                break;
            case WGDenPanelShelvesMessage shelves:
                _shelves = shelves.Keeper;
                Refresh();
                break;
            case WGDenPanelFilesRequest request:
                SendFiles(request.Zone);
                break;
            case WGDenPanelWish wish:
                Run(wish);
                break;
        }
    }

    private void Open(Guid? zone)
    {
        Zone = zone;
        _sentZone = Array.Empty<byte>();
    }

    /// <summary>Sends what has changed on the page that is open.</summary>
    public void Refresh()
    {
        if (_closed)
            return;

        var setup = (_panels.Enabled, _panels.Flags(Player));
        if (_sentSetup != setup)
        {
            _sentSetup = setup;
            SendMessage(_panels.Setup(Player));
        }

        if (!_panels.Enabled)
            return;

        switch (Page)
        {
            case WGDenPanelPage.Zones:
                if (_zones.Changes(_panels.ZoneRows(), row => row.Id) is var (allZones, zones, zonesGone))
                    SendMessage(new WGDenPanelZonesMessage(allZones, zones, zonesGone));
                SendZone();
                break;
            case WGDenPanelPage.People:
                if (_people.Changes(_panels.PersonRows(), row => row.User) is var (allPeople, people, peopleGone))
                    SendMessage(new WGDenPanelPeopleMessage(allPeople, people, peopleGone));
                break;
            case WGDenPanelPage.Server:
                var load = _panels.Load();
                if (load != _sentLoad)
                    SendMessage(new WGDenPanelLoadMessage(_sentLoad = load));

                var server = _panels.Server(_shelves);
                _shelves = server.Open;
                if (IsNew(server, ref _sentServer))
                    SendMessage(new WGDenPanelServerMessage(server));
                break;
        }
    }

    private void SendZone()
    {
        if (Zone is not { } id)
            return;

        if (_panels.Zone(id) is { } zone)
        {
            if (IsNew(zone, ref _sentZone))
                SendMessage(new WGDenPanelZoneMessage(zone));
            return;
        }

        Open(null);
        SendMessage(new WGDenPanelZoneMessage(null));
        Answer(new WGDenPanelAnswer(false, Loc.GetString("wg-den-panel-gone")));
    }

    private void SendFiles(Guid zone)
    {
        if (!WGDenPanelPermissions.Allowed(_panels.Flags(Player), WGDenPanelAction.Rewind))
            Answer(new WGDenPanelAnswer(false, Loc.GetString("wg-den-panel-no-permission")));
        else if (_panels.Files(zone) is { } files)
            SendMessage(files);
        else
            Answer(new WGDenPanelAnswer(false, Loc.GetString("wg-den-panel-gone")));
    }

    private async void Run(WGDenPanelWish wish)
    {
        try
        {
            var number = wish.Action == WGDenPanelAction.PreviewHub ? ++_plans : _plans;
            var answer = await _panels.Run(Player, wish);

            // Rights can be taken away while a plan is drawn.
            if (answer.Plan is { } plan && number == _plans && !_closed && WGDenPanelPermissions.Allowed(_panels.Flags(Player), wish.Action))
                SendMessage(plan);

            Answer(answer);
            _panels.RefreshAll();
        }
        catch (Exception e)
        {
            _log.GetSawmill("wg.den_panel").Error($"{wish.Action} failed for {Player.Name}: {e}");
            Answer(new WGDenPanelAnswer(false, Loc.GetString("wg-den-panel-error")));
        }
    }

    private void Answer(WGDenPanelAnswer answer)
    {
        LastAnswer = answer;
        if (!_closed)
            SendMessage(new WGDenPanelResultMessage(answer.Done, answer.Text));
    }

    /// <summary>Whether something isn't what was sent last. Remembers it.</summary>
    private bool IsNew(object data, ref byte[] sent)
    {
        using var stream = new MemoryStream();
        _serializer.Serialize(stream, data);
        var packed = stream.ToArray();
        if (packed.AsSpan().SequenceEqual(sent))
            return false;

        sent = packed;
        return true;
    }

    /// <summary>The rows of a list as they were sent last.</summary>
    private sealed class Sent<TKey, TRow> where TKey : notnull where TRow : class
    {
        private readonly Dictionary<TKey, TRow> _rows = new();
        private bool _any;

        /// <summary>What to send so that the window has these rows, or null if it has them.</summary>
        public (bool All, List<TRow> Rows, List<TKey> Gone)? Changes(List<TRow> rows, Func<TRow, TKey> key)
        {
            var all = !_any;
            _any = true;
            var there = rows.Select(key).ToHashSet();
            var gone = _rows.Keys.Where(known => !there.Contains(known)).ToList();
            gone.ForEach(known => _rows.Remove(known));
            var changed = rows.FindAll(row => !row.Equals(_rows.GetValueOrDefault(key(row))));
            changed.ForEach(row => _rows[key(row)] = row);
            return all || changed.Count > 0 || gone.Count > 0 ? (all, changed, gone) : null;
        }
    }
}
