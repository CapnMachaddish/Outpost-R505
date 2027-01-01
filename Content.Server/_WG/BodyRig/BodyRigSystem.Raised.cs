using System.Linq;
using System.Threading.Tasks;
using Content.Shared._WG.BodyRig;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.BodyRig;

// The accounts that may have more animation than others. Theirs are the only bodies over the ordinary limits that are
// saved, and only their characters wear one; anybody can see it. An account taken off the list keeps what it saved, and
// its characters have their species' body until it is back on.
public sealed partial class BodyRigSystem
{
    /// <summary>The players here who were told that they have the raised limits.</summary>
    private readonly HashSet<ICommonSession> _toldRaised = new();

    /// <summary>How a player signed in. A field so that tests, whose players are all guests, can say otherwise.</summary>
    private Func<ICommonSession, LoginType> _loginOf = session => session.AuthType;

    private void InitializeRaised()
    {
        Subs.CVar(_cfg, BodyRigCVars.RaisedAccounts, _ => OnRaisedAccounts());
    }

    /// <summary>Whether a list of accounts has a player's, which has to be signed in: a guest picks their own name.</summary>
    public static bool Lists(string accounts, NetUserId user, string name, LoginType login)
    {
        return login == LoginType.LoggedIn
               && accounts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                   .Any(entry => Guid.TryParse(entry, out var id) ? id == user.UserId : entry.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether a player's bodies may have more animation than others'.</summary>
    public bool IsRaised(ICommonSession session)
    {
        return Lists(_cfg.GetCVar(BodyRigCVars.RaisedAccounts), session.UserId, session.Name, _loginOf(session));
    }

    /// <summary>What a player's bodies are checked against.</summary>
    public BodyRigRules.Limits LimitsOf(ICommonSession session)
    {
        return Limits with { Raised = IsRaised(session) };
    }

    /// <summary>The most bytes a player's encoded body may take up.</summary>
    private int MaxBytesOf(ICommonSession session)
    {
        var setting = _cfg.GetCVar(BodyRigCVars.MaxSizeKib);
        return (IsRaised(session) ? Math.Max(setting, BodyRigCaps.RaisedKib) : setting) * 1024;
    }

    /// <summary>The most bytes of a body that is shared: what any account may save now, and never less than by default.</summary>
    private int MostSharedBytes => Math.Max(_cfg.GetCVar(BodyRigCVars.MaxSizeKib), BodyRigCaps.OrdinaryKib) * 1024;

    /// <summary>
    /// Whether a stored body or part moves more than those of ordinary accounts may; null when it couldn't be read. How large one is
    /// was checked when it was saved, and a lower setting takes none off that was.
    /// </summary>
    private async Task<bool?> IsRaised(string hash)
    {
        var data = await GetData(hash);
        if (data == null)
            return _data.ContainsKey(hash) ? false : null;

        return await Task.Run(() => BodyRigCodec.Decode(data, BodyRigPixels.Read) is { } rig && BodyRigCaps.Ordinary.IsExceededBy(rig));
    }

    /// <summary>Lets a humanoid made for a player wear what their account may. It has to be told before it gets its profile.</summary>
    public void SetWearer(EntityUid uid, ICommonSession player)
    {
        if (IsRaised(player))
            EnsureComp<BodyRigRaisedComponent>(uid);
    }

    /// <summary>Whether a humanoid may wear a body: one over the ordinary limits is only for those of listed accounts.</summary>
    private bool MayWear(EntityUid uid, BodyRigData rig)
    {
        return !rig.Raised || HasComp<BodyRigRaisedComponent>(uid);
    }

    private void OnRaisedAccounts()
    {
        foreach (var session in _player.Sessions)
        {
            if (session.Status != SessionStatus.Disconnected && IsRaised(session) != _toldRaised.Contains(session))
                _ = SendLibrary(session);
        }
    }

    /// <summary>What a player's client is told of its own limits, which is noted.</summary>
    private bool TellRaised(ICommonSession session)
    {
        var raised = IsRaised(session);
        if (raised)
            _toldRaised.Add(session);
        else
            _toldRaised.Remove(session);

        return raised;
    }
}
