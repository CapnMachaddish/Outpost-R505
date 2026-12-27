using Content.Shared._WG.Contracts;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._NF.Shipyard.UI;

/// <summary>The Grail's shipyard keeps locked designs available for preview.</summary>
public sealed partial class ShipyardConsoleMenu
{
    private WGRookHullState? _hulls;

    /// <summary>Keep the current filters when the buyer's standing changes.</summary>
    public void UpdateHullProgress(WGRookHullState state)
    {
        _hulls = state;
        PopulateProducts(_lastAvailableProtos, _lastUnavailableProtos, _freeListings, _validId);
    }

    private void MarkHullProgress(VesselRow row)
    {
        if (_hulls == null || row.Vessel is not { } vessel || !_hulls.Progress.TryGetValue(vessel.ID, out var progress))
            return;

        var locked = _hulls.Locked.Contains(vessel.ID);
        var label = new Label { Text = progress, Modulate = locked ? Color.Gold : Color.LightGreen };
        row.VesselDescription.Parent!.AddChild(label);
        label.SetPositionInParent(0);
        if (locked)
        {
            row.Purchase.Text = Loc.GetString("wg-hollow-hull-locked");
            row.Purchase.Disabled = true;
        }
    }
}
