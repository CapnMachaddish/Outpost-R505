using System.Linq;
using Content.Shared._WG.CaseFiles;
using Robust.Client.Player;
using Robust.Shared.Network;

namespace Content.Client._WG.CaseFiles;

/// <summary>
/// The case files this staffer can see: this round's, kept current while any panel shows them, and past rounds' they
/// opened. Which file is open is shared, so the investigator and the ticket panel work on the same one.
/// </summary>
public sealed partial class WGCaseFileClientSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;

    private readonly Dictionary<(int Round, int Id), WGCaseFile> _cases = new();
    private int _watchers;

    /// <summary>The current round, as the server last said.</summary>
    public int Round { get; private set; }

    /// <summary>The open case file, by round and id.</summary>
    public (int Round, int Id)? Active { get; private set; }

    /// <summary>Past rounds with case files, once asked for.</summary>
    public List<int> ArchiveRounds { get; } = new();

    /// <summary>Files, the open one or the archive list changed.</summary>
    public event Action? Changed;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<WGCaseFilesResetMessage>(OnReset);
        SubscribeNetworkEvent<WGCaseFileUpdateMessage>(OnUpdate);
        SubscribeNetworkEvent<WGCaseFileArchiveListMessage>(OnArchiveList);
        SubscribeNetworkEvent<WGCaseFileArchiveMessage>(OnArchive);
    }

    public IEnumerable<WGCaseFile> Cases => _cases.Values;

    public WGCaseFile? Get((int Round, int Id)? key)
    {
        return key is { } k ? _cases.GetValueOrDefault(k) : null;
    }

    /// <summary>The open file, if it belongs to this round and can still be added to.</summary>
    public WGCaseFile? ActiveLive => Get(Active) is { Archived: false } file ? file : null;

    /// <summary>A panel came on screen; the first one starts the updates.</summary>
    public void Watch()
    {
        if (_watchers++ == 0)
            RaiseNetworkEvent(new WGCaseFilesSubscribeMessage(true));
    }

    /// <summary>A panel left the screen; the last one stops the updates.</summary>
    public void Unwatch()
    {
        if (_watchers == 0 || --_watchers > 0)
            return;

        RaiseNetworkEvent(new WGCaseFilesSubscribeMessage(false));
    }

    public void Open((int Round, int Id)? key)
    {
        Active = key;
        Changed?.Invoke();
    }

    public void Create(string title, int? ticketNumber)
    {
        RaiseNetworkEvent(new WGCaseFileCreateMessage(title, ticketNumber));
    }

    public void Rename(int id, string title)
    {
        RaiseNetworkEvent(new WGCaseFileRenameMessage(id, title));
    }

    public void Delete(int id)
    {
        RaiseNetworkEvent(new WGCaseFileDeleteMessage(id));
    }

    /// <summary>Adds entries to the open file of this round; false when none is open.</summary>
    public bool AddToActive(List<WGCaseEntry> entries)
    {
        if (ActiveLive is not { } file || entries.Count == 0)
            return false;

        RaiseNetworkEvent(new WGCaseFileAddMessage(file.Id, entries));
        return true;
    }

    public void RemoveEntry(int id, int entryId)
    {
        RaiseNetworkEvent(new WGCaseFileRemoveEntryMessage(id, entryId));
    }

    public void Paste(WGCaseFile file, List<int> entryIds, NetUserId player)
    {
        RaiseNetworkEvent(new WGCaseFilePasteMessage(file.RoundId, file.Id, entryIds, player));
    }

    public void RequestArchiveList()
    {
        RaiseNetworkEvent(new WGCaseFileArchiveListRequest());
    }

    public void OpenArchive(int round)
    {
        RaiseNetworkEvent(new WGCaseFileArchiveOpenMessage(round));
    }

    private void OnReset(WGCaseFilesResetMessage msg)
    {
        Round = msg.Round;
        foreach (var key in _cases.Keys.Where(k => !_cases[k].Archived).ToList())
        {
            _cases.Remove(key);
        }

        foreach (var file in msg.Cases)
        {
            _cases[(file.RoundId, file.Id)] = file;
        }

        if (Active is { } active && !_cases.ContainsKey(active))
            Active = null;
        Changed?.Invoke();
    }

    private void OnUpdate(WGCaseFileUpdateMessage msg)
    {
        var key = (msg.File.RoundId, msg.File.Id);
        if (msg.Deleted)
        {
            _cases.Remove(key);
            if (Active == key)
                Active = null;
        }
        else
        {
            _cases[key] = msg.File;
            // A file this staffer just made opens for them.
            if (msg.CreatedBy != null && msg.CreatedBy == _player.LocalSession?.Name)
                Active = key;
        }

        Changed?.Invoke();
    }

    private void OnArchiveList(WGCaseFileArchiveListMessage msg)
    {
        ArchiveRounds.Clear();
        ArchiveRounds.AddRange(msg.Rounds);
        Changed?.Invoke();
    }

    private void OnArchive(WGCaseFileArchiveMessage msg)
    {
        foreach (var key in _cases.Keys.Where(k => k.Round == msg.Round).ToList())
        {
            _cases.Remove(key);
        }

        foreach (var file in msg.Cases)
        {
            file.Archived = true;
            _cases[(file.RoundId, file.Id)] = file;
        }

        if (msg.Cases.FirstOrDefault() is { } first)
            Active = (first.RoundId, first.Id);
        Changed?.Invoke();
    }
}
