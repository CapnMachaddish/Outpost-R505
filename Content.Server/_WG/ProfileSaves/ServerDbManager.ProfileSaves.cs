using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>Waits for the saves of a player's characters asked for so far, so a read after it has them.</summary>
    Task WaitForProfileSaves(NetUserId user);
}

public sealed partial class ServerDbManager
{
    public Task WaitForProfileSaves(NetUserId user)
    {
        return _wgProfileWrites.Run(user, () => Task.CompletedTask);
    }
}
