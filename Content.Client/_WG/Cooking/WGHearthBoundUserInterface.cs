using Content.Shared._WG.Cooking;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Cooking;

/// <summary>Opens the hearth window and sends its take-out buttons and its minigames' scores to the server.</summary>
public sealed class WGHearthBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private WGHearthWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGHearthWindow>();
        _window.Title = Loc.GetString("wg-hearth-title-of", ("hearth", EntMan.GetComponent<MetaDataComponent>(Owner).EntityName));
        _window.OnTake += item => SendMessage(new WGHearthTakeMessage(item));
        _window.OnTend += score => SendMessage(new WGOvenTendMessage(score));
        _window.OnFlip += score => SendMessage(new WGPanFlipMessage(score));
        _window.OnSteep += score => SendMessage(new WGKettleSteepMessage(score));
        _window.OnStir += score => SendMessage(new WGStirMessage(score));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not WGHearthState hearth || _window == null)
            return;

        // The stirring game is tinted the colour of what is in the pot on the hob.
        if (hearth.Pot && EntMan.System<SharedContainerSystem>().TryGetContainer(Owner, "wg-hob", out var hob) && hob.ContainedEntities.Count > 0
            && EntMan.System<SharedSolutionContainerSystem>().TryGetSolution(hob.ContainedEntities[0], "pot", out _, out var soup) && soup.Volume > 0)
            _window.Soup = soup.GetColor(IoCManager.Resolve<IPrototypeManager>());
        _window.Update(hearth, EntMan);
    }
}
