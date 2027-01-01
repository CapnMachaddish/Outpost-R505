using Content.Client._WG.Guidebook.Layout;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    /// <summary>Hides the layouts' hidden entries, shows the single rules under the ruleset and gives rows their icons.</summary>
    partial void InitLayout()
    {
        var layout = _entMan.System<WGGuideLayoutSystem>();

        TreeBuilder.AddShaper(shape => layout.Apply(shape));

        var inner = TreeBuilder.Visibility ?? TreeBuilder.StockVisible;
        TreeBuilder.Visibility = layout.WithRules(inner);
        TreeBuilder.IconFor = entry => layout.IconFor(TreeBuilder, entry);
    }
}
