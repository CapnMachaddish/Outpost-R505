using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.PlayerPanel;

namespace Content.Client._WG.AHelpTickets;

/// <summary>Unstick, Provide ID/PDA and Provide Loadout on the Player Panel's Tools tab.</summary>
public sealed partial class WGAssistControl : WGPlayerPanelSectionControl
{
    [Dependency] private IEntityManager _entMan = default!;

    public override string Id => "Assist";

    protected override void Build()
    {
        var block = Block(Loc.GetString(Info.Name));
        block.AddChild(Buttons(
            ActionButton("Unstick", "up-down-left-right", toolTip: Loc.GetString("wg-ahelp-assist-unstick-tooltip")),
            ActionButton("ProvideId", "id-card", toolTip: Loc.GetString("wg-ahelp-assist-id-tooltip")),
            MakeButton(
                Loc.GetString("wg-ahelp-assist-loadout"),
                null,
                _ => WGLoadoutGrantWindow.Open(_entMan, View.User, View.Username),
                "suitcase",
                Loc.GetString("wg-ahelp-action-loadout-tooltip"))));
        AddChild(block);
    }

    protected override void Show(WGPlayerPanelData data)
    {
    }
}
