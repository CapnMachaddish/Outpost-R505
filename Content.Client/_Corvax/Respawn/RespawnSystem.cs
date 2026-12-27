using Content.Shared._Corvax.Respawn;
using Content.Shared.GameTicking; // WOLFGATE(Respawn)

namespace Content.Client._Corvax.Respawn;

public sealed class RespawnSystem : EntitySystem
{
    public TimeSpan? RespawnResetTime { get; private set; }

    public event Action? RespawnReseted;

    public override void Initialize()
    {
        SubscribeNetworkEvent<RespawnResetEvent>(OnRespawnReset);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(OnRoundRestart); // WOLFGATE(Respawn): the server forgets every timer here
    }

    // WOLFGATE(Respawn) START: last round's timer is not shown in the new one
    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        RespawnResetTime = null;
        RespawnReseted?.Invoke();
    }
    // WOLFGATE END

    private void OnRespawnReset(RespawnResetEvent e)
    {
        RespawnResetTime = e.Time;

        RespawnReseted?.Invoke();
    }
}
