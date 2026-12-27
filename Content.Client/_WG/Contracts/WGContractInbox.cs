using Content.Shared._WG.Contracts;

namespace Content.Client._WG.Contracts;

/// <summary>Small buffer for targeted PDA updates which can arrive before their replicated sequence number.</summary>
public sealed class WGContractInbox : EntitySystem
{
    private readonly Queue<WGContractPrivateState> _recent = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGContractPrivateState>(OnState);
    }

    private void OnState(WGContractPrivateState ev)
    {
        if (_recent.Count >= 4)
            _recent.Dequeue();
        _recent.Enqueue(ev);
    }

    /// <summary>Read the page that belongs to this refresh.</summary>
    public WGContractBoardState? Find(int sequence)
    {
        foreach (var entry in _recent)
        {
            if (entry.Sequence == sequence)
                return entry.State;
        }

        return null;
    }
}
