using Content.Client._WG.AdultContent;
using Content.Shared.Chemistry.Reagent;

namespace Content.Client.Chemistry.Visualizers;

public sealed partial class SolutionContainerVisualsSystem
{
    [Dependency] private WGAdultContentClientSystem _wgAdult = default!;

    /// <summary>Whether a drink's own glass is drawn. An adult drink is in an ordinary glass for a viewer with Adult content off.</summary>
    private bool WgShowsGlass(ReagentPrototype drink)
    {
        return drink.WgAdult == null || _wgAdult.Shows(drink.WgAdultToggle);
    }
}
