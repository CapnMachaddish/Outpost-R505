using System.Linq;
using System.Numerics;
using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.Wolfden.Panel;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Wolfden.Panel;

/// <summary>The plan of a hub that isn't built, a square for each tile, and what its colours stand for.</summary>
public sealed class WGDenPlanView : BoxContainer
{
    private const float Scale = 2f;

    private readonly RichTextLabel _name = WGPlayerPanelParts.Rich(string.Empty);
    private readonly Picture _picture = new();
    private readonly WrapContainer _legend = new() { SeparationOverride = 10, CrossSeparationOverride = 2, HorizontalExpand = true };

    /// <summary>How many squares are drawn, for tests.</summary>
    public int Squares => _picture.Runs.Sum(run => run.Length);

    public WGDenPlanView()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;
        Visible = false;
        AddChild(_name);
        AddChild(_picture);
        AddChild(_legend);
    }

    public void Show(WGDenPanelPlanMessage? plan)
    {
        Visible = plan != null;
        _picture.Runs.Clear();
        _legend.RemoveAllChildren();
        if (plan is not { Width: > 0 })
            return;

        WGPlayerPanelParts.SetRich(_name, plan.Name);
        _picture.SetSize = new Vector2(plan.Width, plan.Width) * Scale;
        var colours = plan.Colours.ConvertAll(colour => Color.FromHex(colour.Colour, Color.Black));
        var used = new HashSet<int>();
        var at = 0;
        for (var i = 0; i + 1 < plan.Runs.Length; i += 2)
        {
            var (colour, left) = ((int) plan.Runs[i], (int) plan.Runs[i + 1]);
            if (colour >= colours.Count)
                break;

            used.Add(colour);

            // A run goes on in the next row.
            while (left > 0)
            {
                var (x, y) = (at % plan.Width, at / plan.Width);
                var length = Math.Min(left, plan.Width - x);
                _picture.Runs.Add(new Run(x, y, length, colours[colour]));
                at += length;
                left -= length;
            }
        }

        foreach (var colour in used.Order())
        {
            var swatch = new PanelContainer { PanelOverride = new StyleBoxFlat(colours[colour]), SetSize = new Vector2(12, 12), VerticalAlignment = VAlignment.Center };
            _legend.AddChild(WGPlayerPanelParts.Side(4, swatch, WGPlayerPanelParts.Label(plan.Colours[colour].Name, WGPanelStyle.Small)));
        }
    }

    private readonly record struct Run(int X, int Y, int Length, Color Colour);

    private sealed class Picture : Control
    {
        public readonly List<Run> Runs = new();

        public Picture()
        {
            HorizontalAlignment = HAlignment.Left;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            var scale = Scale * UIScale;
            foreach (var run in Runs)
            {
                handle.DrawRect(UIBox2.FromDimensions(new Vector2(run.X, run.Y) * scale, new Vector2(run.Length, 1) * scale), run.Colour);
            }
        }
    }
}
