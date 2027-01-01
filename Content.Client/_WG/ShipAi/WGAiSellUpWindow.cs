using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._NF.Bank;
using Content.Shared._WG.ShipAi;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.ShipAi;

/// <summary>Shows an AI what the station pays for its ship, or why it won't, and sells it on a confirmed press.</summary>
public sealed class WGAiSellUpWindow : DefaultWindow
{
    private const float TextWidth = 380f;

    private readonly RichTextLabel _offer = new() { MaxWidth = TextWidth };
    private readonly RichTextLabel _help = new() { MaxWidth = TextWidth };
    private readonly RichTextLabel _refusal = new() { MaxWidth = TextWidth, Visible = false };
    private readonly WGWarnButton _sell = new();

    /// <summary>Raised once the sale is confirmed.</summary>
    public event Action? OnSell;

    public WGAiSellUpWindow()
    {
        Title = Loc.GetString("wg-ship-ai-sell-title");
        MinSize = new Vector2(420, 0);
        Resizable = false;
        _help.SetMessage(Loc.GetString("wg-ship-ai-sell-help"));
        _sell.Text = Loc.GetString("wg-ship-ai-sell-button");
        _sell.Warning = Loc.GetString("wg-ship-ai-sell-warning");
        _sell.OnConfirmed += _ => OnSell?.Invoke();
        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Margin = new Thickness(6, 4, 6, 6),
            Children = { _offer, _help, _refusal, _sell },
        });
    }

    public void UpdateState(WGAiSellUpEuiState state)
    {
        _offer.Visible = state.CanSell;
        _help.Visible = state.CanSell;
        if (state.CanSell)
            _offer.SetMessage(Loc.GetString("wg-ship-ai-sell-offer", ("station", state.Station), ("ship", state.Ship),
                ("price", BankSystemExtensions.ToSpesoString(state.Price))));
        _refusal.Visible = state.Refusal != null;
        if (state.Refusal is { } refusal)
            _refusal.SetMessage(refusal, defaultColor: Color.OrangeRed);
        _sell.Disabled = !state.CanSell;
    }
}
