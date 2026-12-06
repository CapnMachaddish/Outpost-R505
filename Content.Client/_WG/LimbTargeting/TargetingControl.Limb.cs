using Content.Shared._Shitmed.Targeting;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Shitmed.UserInterface.Systems.Targeting.Widgets;

public sealed partial class TargetingControl
{
    /// <summary>The height of a line over the doll, and how far it can reach to the left of it.</summary>
    private const int WgLine = 18;
    private const int WgWidth = 320;

    private Label? _wgLimb;

    /// <summary>What is written over the doll, for tests.</summary>
    public string WgText => _wgLimb is { Visible: true } label ? label.Text ?? string.Empty : string.Empty;

    /// <summary>
    /// Names the limb aimed at over the doll, with what that is on the body under the cursor; nothing when any of the
    /// zone's will do and there is no such body.
    /// </summary>
    public void WgShowAim(TargetBodyPart part, byte limb, string? found = null)
    {
        var aim = limb > 0 ? Loc.GetString("wg-limb-targeting-limb", ("part", WgPartName(part)), ("limb", limb)) : WgPartName(part);
        var text = found != null ? $"{aim}\n{found}" : limb > 0 ? aim : string.Empty;
        if (_wgLimb == null)
        {
            if (text.Length == 0)
                return;

            _wgLimb = new Label
            {
                HorizontalAlignment = HAlignment.Right,
                Align = Label.AlignMode.Right,
                VerticalAlignment = VAlignment.Top,
                MouseFilter = MouseFilterMode.Ignore,
                FontColorShadowOverride = Color.Black,
            };
            TargetDoll.Parent!.AddChild(_wgLimb);
        }

        _wgLimb.Visible = text.Length > 0;
        if (_wgLimb.Text == text)
            return;

        _wgLimb.Text = text;
        _wgLimb.Margin = new Thickness(-WgWidth, -WgLine * text.Split('\n').Length, 0, 0);
    }

    /// <summary>A zone's name; the groin is where the tails and segments are.</summary>
    public static string WgPartName(TargetBodyPart part)
    {
        if (part == TargetBodyPart.Groin)
            return Loc.GetString("wg-limb-targeting-tail");

        var key = part.ToString().Replace("Left", "left-").Replace("Right", "right-").ToLowerInvariant();
        return Loc.GetString($"targeting-part-{key}");
    }
}
