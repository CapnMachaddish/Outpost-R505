using System.Linq;
using Content.Shared._WG.BioAugments;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.BioAugments;

/// <summary>Show each installed mutation and its stage under the scanner's organ findings.</summary>
public sealed class WGBioScanList : BoxContainer
{
    private readonly IPrototypeManager _proto = IoCManager.Resolve<IPrototypeManager>();
    private readonly Dictionary<string, int> _shown = new();

    public WGBioScanList()
    {
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        Visible = false;
    }

    /// <summary>Rebuild the rows only when the scanned loadout changes.</summary>
    public void Populate(IReadOnlyDictionary<string, int>? stages)
    {
        if (_shown.Count == (stages?.Count ?? 0) && _shown.All(p => stages!.GetValueOrDefault(p.Key) == p.Value))
            return;

        _shown.Clear();
        RemoveAllChildren();
        Visible = stages is { Count: > 0 };
        if (stages == null || stages.Count == 0)
            return;

        AddChild(new Label
        {
            Text = Loc.GetString("wg-bio-scan-header"),
            StyleClasses = { "LabelHeading" },
            Margin = new Thickness(0, 8, 0, 0),
        });
        AddChild(new PanelContainer { StyleClasses = { "LowDivider" }, Margin = new Thickness(0, 2, 0, 4) });
        foreach (var (id, stage) in stages.OrderBy(p => p.Key))
        {
            _shown[id] = stage;
            if (!_proto.TryIndex<WGBioAugmentPrototype>(id, out var mutation))
                continue;

            AddChild(new Label
            {
                Text = Loc.GetString("wg-bio-scan-row", ("name", Loc.GetString(mutation.Name)), ("stage", stage)),
                ToolTip = Loc.GetString(mutation.Description),
            });
        }
    }
}
