using Content.Client._WG.FactionLock;

namespace Content.Client._NF.LateJoin.Windows;

public sealed partial class PickerWindow
{
    /// <summary>Joins as <paramref name="jobId"/>, first warning when the spawn would lock the character to a faction.</summary>
    private void ConfirmFactionLockAndJoin(NetEntity station, string jobId) =>
        _entitySystem.GetEntitySystem<WGFactionLockClientSystem>().ConfirmJobs(new[] { jobId }, () => JoinGame(station, jobId));
}
