using System.Numerics;
using Content.Shared._WG.Cooking;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.Cooking;

/// <summary>A window that is one minigame over one dish: it opens straight into the game and sends its score.</summary>
public abstract class WGGarnishBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DefaultWindow? _window;
    private WGMinigamePanel? _panel;

    /// <summary>The loc prefix of the game's title and hint.</summary>
    protected abstract string Key { get; }

    /// <summary>Makes the game for a dish, given its picture.</summary>
    protected abstract WGMinigame Game(Robust.Client.Graphics.Texture? dish);

    /// <summary>The message that carries the score back.</summary>
    protected abstract BoundUserInterfaceMessage Score(float score);

    /// <summary>The minigame on show, if any.</summary>
    public WGMinigame? Playing => _panel?.Game;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = Loc.GetString(Key + "-title");
        _window.MinSize = new Vector2(520, 440);
        _panel = new WGMinigamePanel();
        // Stepping back from the only thing in the window closes it.
        _panel.OnLeft += Close;
        _window.Contents.AddChild(_panel);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not WGGarnishState garnish || _panel == null || _panel.Game != null)
            return;

        var game = Game(WGMinigameArt.Icon(garnish.Prototype));
        game.OnFinished += score => SendMessage(Score(score));
        _panel.Open(game, Loc.GetString(Key + "-over", ("dish", garnish.Dish)), Loc.GetString(Key + "-hint"));
    }
}

/// <summary>The pepper mill's window: the grinding minigame over the dish being seasoned.</summary>
public sealed class WGMillBoundUserInterface(EntityUid owner, Enum uiKey) : WGGarnishBoundUserInterface(owner, uiKey)
{
    protected override string Key => "wg-grind-game";

    protected override WGMinigame Game(Robust.Client.Graphics.Texture? dish) => new WGGrindMinigame { Dish = dish };

    protected override BoundUserInterfaceMessage Score(float score) => new WGMillGrindMessage(score);
}

/// <summary>The serving platter's window: the plating minigame over the dish being laid out.</summary>
public sealed class WGPlatterBoundUserInterface(EntityUid owner, Enum uiKey) : WGGarnishBoundUserInterface(owner, uiKey)
{
    protected override string Key => "wg-plate-game";

    protected override WGMinigame Game(Robust.Client.Graphics.Texture? dish) => new WGPlateMinigame { Dish = dish };

    protected override BoundUserInterfaceMessage Score(float score) => new WGPlatterPlateMessage(score);
}
