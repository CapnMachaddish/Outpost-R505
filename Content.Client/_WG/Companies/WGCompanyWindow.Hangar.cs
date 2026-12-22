using Content.Client._WG.RoundSetup;
using Content.Client._WG.ShipPreview.UI;
using Content.Client.UserInterface.Controls;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.Companies;
using Content.Shared._WG.RoundSetup;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Companies;

public sealed partial class WGCompanyWindow
{
    private int _licenceOffer;
    private ShipPreviewWindow? _shipPreview;

    /// <summary>Shows a design in the window's one previewer, opening it if needed.</summary>
    private void PreviewVessel(string vessel)
    {
        if (!_prototypes.TryIndex<VesselPrototype>(vessel, out var prototype))
            return;
        if (_shipPreview is not { IsOpen: true })
        {
            _shipPreview = ShipPreviewWindow.Open(prototype);
            return;
        }
        _shipPreview.SetVessel(prototype);
        _shipPreview.MoveToFront();
    }

    /// <summary>The company's fleet licences: launch one copy of each design per round, buy more, set the launch fee.</summary>
    private Control BuildHangar(WGCompanyDetail own)
    {
        var page = Column(10);
        page.AddChild(Paragraph(Text("hangar-help")));
        if (own.Players < WGCompanyPolicy.MinimumFleetMembers)
            page.AddChild(Paragraph(Text("hangar-members-needed", ("count", WGCompanyPolicy.MinimumFleetMembers))));
        var fleet = Column(6);
        fleet.AddChild(Heading("hangar-licences", ("count", own.Licences.Length), ("max", WGCompanyPolicy.MaximumLicences)));
        if (own.Licences.Length == 0)
            fleet.AddChild(Paragraph(Text("hangar-empty")));
        var canLaunch = Has(own, WGCompanyPermissions.Launch);
        var manages = Has(own, WGCompanyPermissions.ManageHangar);
        foreach (var licence in own.Licences)
        {
            var registry = WGCompanyPolicy.RegistryFee(licence.ShipyardPrice, own.LaunchedThisRound);
            var info = Column(2);
            // Clipped, so a long ship name can't widen the row and push its buttons out of the window.
            var title = licence.ShipName.Length > 0 ? Text("profile-ship", ("name", licence.ShipName), ("design", licence.Name)) : licence.Name;
            info.AddChild(new Label { Text = title, ToolTip = title, ClipText = true, StyleClasses = { "LabelHeading" } });
            info.AddChild(new Label { Text = licence.Launched ? Text("hangar-out") : Text("hangar-ready", ("registry", Credits(registry)),
                ("fee", Credits(own.LaunchFee))), ClipText = true });
            var row = Row(info, Button("hangar-preview", () => PreviewVessel(licence.Vessel), !_prototypes.HasIndex<VesselPrototype>(licence.Vessel)));
            info.HorizontalExpand = true;
            if (canLaunch)
            {
                var launch = Button("hangar-launch", () =>
                {
                    Send(new WGCompanyRequest(WGCompanyAction.Launch) { CompanyId = own.Id, LicenceId = licence.Id });
                    UserInterfaceManager.GetUIController<WGRoundSetupUIController>().OpenCrews();
                }, licence.Launched);
                launch.AddStyleClass("ButtonAccept");
                row.AddChild(launch);
            }
            if (IsOwner(own) && !licence.Launched)
                row.AddChild(Confirm("hangar-sell", () => Send(new WGCompanyRequest(WGCompanyAction.SellLicence) { CompanyId = own.Id, LicenceId = licence.Id })));
            var entry = Column(6);
            entry.AddChild(row);
            if (canLaunch || manages)
            {
                var name = new LineEdit { Text = licence.ShipName, PlaceHolder = Text("hangar-ship-name"), HorizontalExpand = true,
                    ToolTip = Text("hangar-ship-name-help"), IsValid = value => WGRoundSetupPolicy.TryNormalizeTitle(value, out _) };
                void SaveName() => Send(new WGCompanyRequest(WGCompanyAction.SetLicenceName) { CompanyId = own.Id, LicenceId = licence.Id, Name = name.Text });
                name.OnTextEntered += _ => SaveName();
                entry.AddChild(Row(name, Button("save", SaveName)));
            }
            fleet.AddChild(Card(entry));
        }
        page.AddChild(Card(fleet));
        if (!manages)
            return page;

        // The owner has every permission; a rank that manages the hangar buys ships but doesn't set the fee.
        var owner = Column(6);
        owner.AddChild(Heading(IsOwner(own) ? "hangar-owner" : "hangar-manage"));
        if (IsOwner(own))
        {
            var fee = Number(Text("hangar-launch-fee"), own.LaunchFee);
            owner.AddChild(Row(new Label { Text = Text("hangar-launch-fee") }, fee, Button("save", () =>
                Send(new WGCompanyRequest(WGCompanyAction.SetLaunchFee) { CompanyId = own.Id, Amount = ParseNumber(fee) }))));
            owner.AddChild(Paragraph(Text("hangar-launch-fee-help")));
        }
        if (own.Licences.Length < WGCompanyPolicy.MaximumLicences && own.LicenceOffers.Length > 0)
        {
            var picker = new OptionButton { HorizontalExpand = true };
            for (var i = 0; i < own.LicenceOffers.Length; i++)
                picker.AddItem(Text("hangar-offer", ("name", own.LicenceOffers[i].Name), ("price", Credits(own.LicenceOffers[i].Price))), i);
            _licenceOffer = Math.Clamp(_licenceOffer, 0, own.LicenceOffers.Length - 1);
            picker.SelectId(_licenceOffer);
            picker.OnItemSelected += args =>
            {
                picker.SelectId(args.Id);
                _licenceOffer = args.Id;
                if (_shipPreview is { IsOpen: true })
                    PreviewVessel(own.LicenceOffers[args.Id].Vessel);
            };
            var buy = new ConfirmButton { Text = Text("hangar-buy"), ConfirmationText = Text("confirm") };
            buy.OnPressed += _ => Send(new WGCompanyRequest(WGCompanyAction.BuyLicence)
            {
                CompanyId = own.Id, Vessel = own.LicenceOffers[_licenceOffer].Vessel,
            });
            owner.AddChild(Row(picker, Button("hangar-preview", () => PreviewVessel(own.LicenceOffers[_licenceOffer].Vessel)), buy));
            owner.AddChild(Paragraph(Text("hangar-buy-help", ("multiplier", WGCompanyPolicy.LicenceMultiplier),
                ("minimum", Credits(WGCompanyPolicy.LicenceMinimum)))));
        }
        page.AddChild(Card(owner));
        return page;
    }
}
