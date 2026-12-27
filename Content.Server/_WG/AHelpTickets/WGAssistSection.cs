using Content.Server._WG.PlayerPanel;
using Content.Server.Administration.Systems;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;

namespace Content.Server._WG.AHelpTickets;

/// <summary>
/// The ticket panel's help for a player, on the Player Panel's Tools tab: Unstick, Provide ID/PDA and Provide Loadout.
/// The loadout has a window of its own, which asks for the price.
/// </summary>
public sealed partial class WGAssistSection : WGPlayerPanelSection
{
    [Dependency] private AHelpTicketSystem _tickets = default!;
    [Dependency] private BwoinkSystem _bwoink = default!;

    public const string Unstick = "Unstick";
    public const string ProvideId = "ProvideId";

    public override string Id => "Assist";
    public override string Tab => WGPlayerPanelIds.Tools;
    public override LocId Name => "wg-ahelp-assist-section";
    public override string Icon => "hands-holding";

    public override AdminFlags Flags => AdminFlags.Admin;

    public override int Order => 10;

    public override IReadOnlyList<WGPlayerPanelAction> Actions { get; } = new WGPlayerPanelAction[]
    {
        new(Unstick, "wg-ahelp-assist-unstick", AdminFlags.Admin),
        new(ProvideId, "wg-ahelp-assist-id", AdminFlags.Admin),
    };

    /// <summary>Staff who may answer this player's ahelp, event staff among them, as on the ticket panel.</summary>
    public override bool Allows(WGPlayerPanelRequest request)
    {
        return _bwoink.WGCanAnswer(request.Viewer, request.Subject.User);
    }

    public override WGPlayerPanelData? GetData(WGPlayerPanelRequest request, object? loaded)
    {
        return null;
    }

    public override WGPlayerPanelResult Run(WGPlayerPanelRequest request, string action, WGPlayerPanelArgs? args)
    {
        var user = request.Subject.User;
        // Both put things in the player's hands or tell them something, so they have to be in the body.
        if (request.Subject.Session?.AttachedEntity != request.Body)
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-ahelp-assist-not-in-body"));

        switch (action)
        {
            case Unstick:
                var moved = _tickets.Unstick(request.Viewer, user, request.Body, out var unstuck);
                return new WGPlayerPanelResult(moved, unstuck);
            case ProvideId:
                var given = _tickets.ProvideId(request.Viewer, user, request.Body, out var card);
                return new WGPlayerPanelResult(given, card);
            default:
                return base.Run(request, action, args);
        }
    }
}
