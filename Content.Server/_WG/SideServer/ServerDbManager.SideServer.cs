using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.SideServer;
using Content.Shared._WG.SideServer;
using Content.Shared.Preferences;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>Tells the database layer who this server is among those that share the database.</summary>
    void SetSide(WGSideIdentity side);

    /// <inheritdoc cref="ServerDbBase.WGRegisterSide"/>
    Task<bool> RegisterSide();

    /// <inheritdoc cref="ServerDbBase.WGBeatSide"/>
    Task<WGSideBeat> BeatSide();

    /// <inheritdoc cref="ServerDbBase.WGLeaveSide"/>
    Task LeaveSide();

    /// <inheritdoc cref="ServerDbBase.WGForgetSide"/>
    Task<bool> ForgetSide(string serverName);

    /// <inheritdoc cref="ServerDbBase.WGClaimAccount"/>
    Task<WGLeaseClaim> ClaimAccount(NetUserId user, CancellationToken cancel = default, bool moving = false);

    /// <inheritdoc cref="ServerDbBase.WGWantedElsewhere"/>
    Task<bool> WantedElsewhere(NetUserId user);

    /// <inheritdoc cref="ServerDbBase.WGReleaseAccount"/>
    Task ReleaseAccount(NetUserId user);

    /// <inheritdoc cref="ServerDbBase.WGHeldBySide"/>
    Task<bool> HeldBySide(NetUserId user);

    /// <inheritdoc cref="ServerDbBase.WGSaveHardware"/>
    Task<bool> SaveHardware(NetUserId user, int slot, HumanoidCharacterProfile changed);

    /// <inheritdoc cref="ServerDbBase.WGSendMail"/>
    Task<bool> SendMail(NetUserId user, int slot, string name, int amount, int kind, string note);

    /// <inheritdoc cref="ServerDbBase.WGAccountsWithMail"/>
    Task<List<Guid>> AccountsWithMail();

    /// <summary>Pays an account's waiting money in, after its earlier saves. See <see cref="ServerDbBase.WGPayMail"/>.</summary>
    Task<List<WGPaidMail>> PayMail(NetUserId user, IReadOnlyDictionary<int, int>? expected = null);

    /// <inheritdoc cref="ServerDbBase.WGMailFor"/>
    Task<List<WGWaitingMail>> WaitingMail(NetUserId user);
}

public sealed partial class ServerDbManager
{
    /// <summary>Only a side server has one. The role is read before the first connection is made.</summary>
    private WGSideWriteGuard? _wgSideGuard;

    private void WGAddSideGuard(DbContextOptionsBuilder builder)
    {
        if (WGSideServerManager.RoleOf(_cfg.GetCVar(WGSideServerCVars.Role)) != WGSideRole.Side)
            return;

        _wgSideGuard ??= new WGSideWriteGuard();
        builder.AddInterceptors(_wgSideGuard);
    }

    public void SetSide(WGSideIdentity side)
    {
        _db.WGSide = side;
        if (_wgSideGuard != null)
            _wgSideGuard.Armed = true;
    }

    public Task<bool> RegisterSide() => WGWrite(() => _db.WGRegisterSide());

    public Task<WGSideBeat> BeatSide() => WGWrite(() => _db.WGBeatSide());

    public Task LeaveSide()
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.WGLeaveSide());
    }

    public Task<bool> ForgetSide(string serverName) => WGWrite(() => _db.WGForgetSide(serverName));

    public Task<WGLeaseClaim> ClaimAccount(NetUserId user, CancellationToken cancel = default, bool moving = false) => WGWrite(() => _db.WGClaimAccount(user, cancel, moving));

    public Task<bool> WantedElsewhere(NetUserId user)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.WGWantedElsewhere(user));
    }

    public Task ReleaseAccount(NetUserId user)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.WGReleaseAccount(user));
    }

    public Task<bool> HeldBySide(NetUserId user)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.WGHeldBySide(user));
    }

    public async Task<bool> SaveHardware(NetUserId user, int slot, HumanoidCharacterProfile changed)
    {
        var saved = false;
        await _wgProfileWrites.Run(user, async () => saved = await WGWrite(() => _db.WGSaveHardware(user, slot, changed)));
        return saved;
    }

    public Task<bool> SendMail(NetUserId user, int slot, string name, int amount, int kind, string note)
    {
        return WGWrite(() => _db.WGSendMail(user, slot, name, amount, kind, note));
    }

    public Task<List<Guid>> AccountsWithMail()
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.WGAccountsWithMail());
    }

    public async Task<List<WGPaidMail>> PayMail(NetUserId user, IReadOnlyDictionary<int, int>? expected = null)
    {
        var paid = new List<WGPaidMail>();
        await _wgProfileWrites.Run(user, async () => paid = await WGWrite(() => _db.WGPayMail(user, expected)));
        return paid;
    }

    public Task<List<WGWaitingMail>> WaitingMail(NetUserId user)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.WGMailFor(user));
    }

    private Task<T> WGWrite<T>(Func<Task<T>> command)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(command);
    }
}
