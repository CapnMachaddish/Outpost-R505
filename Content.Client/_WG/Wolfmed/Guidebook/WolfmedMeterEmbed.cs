using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Client._WG.Wolfmed.Overlays;
using Content.Client.Guidebook.Richtext;
using Content.Shared._WG.Wolfmed.Consciousness;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.Wolfmed.Guidebook;

/// <summary>Pairs a sample from the HUD renderer with the guidebook's explanation.</summary>
[UsedImplicitly]
public sealed class WolfmedMeterEmbed : BoxContainer, IDocumentTag
{
    private readonly TextureRect _icon = new()
    {
        TextureScale = new Vector2(3, 3),
        VerticalAlignment = VAlignment.Top,
        Margin = new Thickness(0, 0, 10, 0),
    };

    private WolfmedMeterSystem _meters = default!;
    private WolfmedReading _reading;

    /// <summary>The sample shown beside this paragraph.</summary>
    public WolfmedCondition Condition => _reading.Condition;

    /// <summary>Use representative reserve values for the three upright conditions.</summary>
    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!args.TryGetValue("State", out var name) ||
            !Enum.TryParse<WolfmedCondition>(name, out var state) || !Enum.IsDefined(state))
            return false;

        _reading = new WolfmedReading(state, state switch
        {
            WolfmedCondition.Functional => 100,
            WolfmedCondition.Wounded => 62,
            WolfmedCondition.Severe => 20,
            _ => 0,
        });
        _meters = IoCManager.Resolve<IEntityManager>().System<WolfmedMeterSystem>();
        _icon.Texture = _meters.Meter(_reading, animate: true);
        HorizontalExpand = true;
        Orientation = LayoutOrientation.Horizontal;
        AddChild(_icon);
        control = this;
        return true;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (VisibleInTree && WolfmedMeter.Timed(Condition))
            _icon.Texture = _meters.Meter(_reading, animate: true);
    }
}
