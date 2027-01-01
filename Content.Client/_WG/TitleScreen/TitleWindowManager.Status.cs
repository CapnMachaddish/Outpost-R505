using Content.Shared._WG.TitleScreen;
using Content.Shared.CCVar;

namespace Content.Client.GameTicking.Managers;

public sealed partial class TitleWindowManager
{
    private string? _details;

    /// <summary>Sets the shift details shown after the server name, or clears them with null.</summary>
    public void SetDetails(string? details)
    {
        if (_details == details)
            return;

        _details = details;
        OnHostnameChange(_cfg.GetCVar(Robust.Shared.CVars.GameHostName));
    }

    /// <summary>
    /// The server's name without its hub tags, in place of "hostname - game title", followed by the shift details.
    /// </summary>
    private string WolfgateTitle(string hostname, string gameTitle)
    {
        var name = gameTitle;
        if (_cfg.GetCVar(CCVars.GameHostnameInTitlebar))
        {
            var host = WGServerName.Clean(hostname);
            if (host.Length > 0)
                name = host;
        }

        return string.IsNullOrEmpty(_details)
            ? name
            : Loc.GetString("wg-title-screen-window", ("name", name), ("details", _details));
    }
}
