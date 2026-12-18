using Content.Shared.Salvage.Expeditions;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Salvage.UI;

public sealed partial class SalvageExpeditionWindow
{
    /// <summary>Stands in for the offers while no site is free; null while there is something else to show.</summary>
    private Label? _wgNoSites;

    /// <summary>Puts the notice up when planet expeditions are on and no site is free.</summary>
    private void WgShowNoSites(SalvageExpeditionConsoleState state)
    {
        _wgNoSites = null;
        if (!state.WgNoSites || state.Claimed)
            return;

        _wgNoSites = new Label
        {
            HorizontalExpand = true,
            HorizontalAlignment = HAlignment.Center,
            Margin = new Thickness(5f, 20f),
        };
        Container.AddChild(_wgNoSites);
        WgUpdateNoSites();
    }

    /// <summary>Counts down to the next check.</summary>
    private void WgUpdateNoSites()
    {
        if (_wgNoSites == null)
            return;

        var left = _nextOffer - _timing.CurTime;
        if (left < TimeSpan.Zero)
            left = TimeSpan.Zero;

        _wgNoSites.Text = Loc.GetString("wg-expedition-window-no-sites", ("time", left.ToString(@"mm\:ss")));
    }
}
