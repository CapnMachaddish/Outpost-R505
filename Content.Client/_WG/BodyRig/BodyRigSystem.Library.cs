using Content.Shared._WG.BodyRig;

namespace Content.Client._WG.BodyRig;

// The local player's library of saved bodies, kept by the server.
public sealed partial class BodyRigSystem
{
    private List<BodyRigEntry>? _library;
    private int _lastRequest;

    /// <summary>Whether the server lets this player's bodies have more animation.</summary>
    private bool _raised;

    /// <summary>The bodies saved before a save's answer, by request number, to remember under the hash it gets.</summary>
    private readonly Dictionary<int, BodyRigData> _saving = new();

    /// <summary>The local player's saved bodies, or null until the server has sent them.</summary>
    public IReadOnlyList<BodyRigEntry>? Library => _library;

    public event Action? LibraryUpdated;

    /// <summary>Raised with a page of what players share.</summary>
    public event Action<BodyRigSharedEvent>? SharedReceived;

    /// <summary>Raised with the server's answer to a <see cref="Save"/>.</summary>
    public event Action<BodyRigSaveResultEvent>? SaveAnswered;

    private void InitializeLibrary()
    {
        SubscribeNetworkEvent<BodyRigLibraryEvent>(OnLibrary);
        SubscribeNetworkEvent<BodyRigSaveResultEvent>(OnSaveResult);
        SubscribeNetworkEvent<BodyRigSharedEvent>(ev => SharedReceived?.Invoke(ev));
    }

    public void RequestLibrary()
    {
        RaiseNetworkEvent(new BodyRigLibraryRequestEvent());
    }

    /// <summary>
    /// Saves a body: a new entry for id 0, otherwise a change to that entry. A null body only renames it. Returns
    /// the request number its <see cref="SaveAnswered"/> will carry.
    /// </summary>
    /// <param name="slot">The character slot a new entry is offered to, or null for every character.</param>
    /// <param name="part">Whether it is a part to add to bodies, not a whole one.</param>
    public int Save(int id, string name, BodyRigData? body, int? slot = null, bool part = false)
    {
        var request = ++_lastRequest;
        if (body != null)
            _saving[request] = body.Clone();

        var packed = body == null ? null : BodyRigCodec.Encode(body, BodyRigForm.Packed);
        RaiseNetworkEvent(new BodyRigSaveEvent(request, id, name, packed, slot, part));
        return request;
    }

    /// <summary>Offers an entry to the character in a slot only, or to every character for null.</summary>
    public void SetScope(int id, int? slot)
    {
        RaiseNetworkEvent(new BodyRigScopeEvent(id, slot));
    }

    /// <summary>Shares an entry with every player on the server, or stops sharing it.</summary>
    public void Publish(int id, bool published)
    {
        RaiseNetworkEvent(new BodyRigPublishEvent(id, published));
    }

    /// <summary>Asks for a page of what players share, which <see cref="SharedReceived"/> brings.</summary>
    public void RequestShared(bool part, string search, int page)
    {
        RaiseNetworkEvent(new BodyRigSharedRequestEvent(part, search, page));
    }

    /// <summary>What the server checks a body against.</summary>
    public BodyRigRules.Limits Limits => new(
        _cfg.GetCVar(BodyRigCVars.MaxCanvas),
        _cfg.GetCVar(BodyRigCVars.MaxParts),
        _cfg.GetCVar(BodyRigCVars.MaxHolders),
        _cfg.GetCVar(BodyRigCVars.MaxMovers),
        _cfg.GetCVar(BodyRigCVars.MinPixels),
        _cfg.GetCVar(BodyRigCVars.MaxMounts),
        MaxFrames: _cfg.GetCVar(BodyRigCVars.MaxFrames),
        MaxPoses: _cfg.GetCVar(BodyRigCVars.MaxPoses),
        MaxLoops: _cfg.GetCVar(BodyRigCVars.MaxLoops),
        Budget: _cfg.GetCVar(BodyRigCVars.Budget),
        Costs: BodyRigCostPrototype.Read(_proto),
        Raised: _raised);

    public void Delete(int id)
    {
        RaiseNetworkEvent(new BodyRigDeleteEvent(id));
    }

    /// <summary>
    /// Offers the bodies kept for a slot to every character, as the server does when that slot's character is
    /// deleted. The server sends no new library for that, so the one held here would go on naming the slot.
    /// </summary>
    public void ReleaseSlot(int slot)
    {
        if (_library == null)
            return;

        var released = false;
        for (var i = 0; i < _library.Count; i++)
        {
            var entry = _library[i];
            if (entry.Slot != slot)
                continue;

            _library[i] = new BodyRigEntry(entry.Id, entry.Name, entry.Hash, null, entry.Part, entry.Published);
            released = true;
        }

        if (released)
            LibraryUpdated?.Invoke();
    }

    private void OnLibrary(BodyRigLibraryEvent ev)
    {
        _library = ev.Entries;
        _raised = ev.Raised;
        LibraryUpdated?.Invoke();
    }

    private void OnSaveResult(BodyRigSaveResultEvent ev)
    {
        if (_saving.Remove(ev.Request, out var body) && ev.Entry != null)
            Remember(ev.Entry.Hash, body);

        SaveAnswered?.Invoke(ev);
    }
}
