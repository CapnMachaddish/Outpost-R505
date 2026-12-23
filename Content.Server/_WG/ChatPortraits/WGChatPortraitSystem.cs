using Content.Server._WG.Headshot;
using Content.Shared._WG.ChatPortraits;
using Robust.Shared.Configuration;
using Robust.Shared.Player;

namespace Content.Server._WG.ChatPortraits;

/// <summary>Decides, as a line is sent, whether a listener gets the speaker's headshot beside it.</summary>
public sealed partial class WGChatPortraitSystem : EntitySystem
{
    [Dependency] private INetConfigurationManager _netCfg = default!;
    [Dependency] private HeadshotSystem _headshots = default!;

    /// <summary>
    /// The hash of the speaker's headshot, which the listener's client may then download, or null when the listener has
    /// the option off or couldn't see the headshot by examining the speaker now. The caller has checked that the line
    /// goes out under the speaker's own name and voice.
    /// </summary>
    public string? Show(EntityUid speaker, EntityUid listener, ICommonSession session)
    {
        if (!HasComp<HeadshotComponent>(speaker) || !_netCfg.GetClientCVar(session.Channel, WGChatPortraitCVars.Enabled))
            return null;

        return _headshots.ShowInChat(speaker, listener, session);
    }
}
