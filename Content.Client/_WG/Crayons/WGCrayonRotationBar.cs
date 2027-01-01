using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Crayons;

/// <summary>The crayon window's rotation slider, with the selected drawing turned as it will be drawn.</summary>
public sealed class WGCrayonRotationBar : BoxContainer
{
    private const int Step = 15;

    private readonly Slider _slider;
    private readonly Label _label;
    private readonly Preview _preview;

    /// <summary>The drawing to preview and its color.</summary>
    public Func<(Texture? Texture, Color Color)>? Drawing
    {
        set => _preview.Drawing = value;
    }

    /// <summary>The slider was moved to another rotation.</summary>
    public event Action<Angle>? OnRotated;

    private int _degrees;

    public WGCrayonRotationBar()
    {
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 8;
        Margin = new Thickness(0, 0, 0, 8);

        _label = new Label { MinWidth = 110 };
        _slider = new Slider
        {
            MinValue = 0,
            MaxValue = 360 - Step,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        };
        _preview = new Preview { SetSize = new Vector2(48, 48) };

        AddChild(_label);
        AddChild(_slider);
        AddChild(_preview);

        _slider.OnValueChanged += _ => OnSlide();
        Show(0);
    }

    /// <summary>Puts the slider at a rotation without reporting it.</summary>
    public void SetRotation(Angle rotation)
    {
        // The slider turns clockwise, angles in the world counterclockwise.
        var degrees = (int) Math.Round(-rotation.Degrees / Step) * Step;
        Show((degrees % 360 + 360) % 360);
        _slider.SetValueWithoutEvent(_degrees);
    }

    private void OnSlide()
    {
        var degrees = (int) MathF.Round(_slider.Value / Step) * Step;
        if (degrees == _degrees)
            return;

        Show(degrees);
        OnRotated?.Invoke(Angle.FromDegrees(-degrees));
    }

    private void Show(int degrees)
    {
        _degrees = degrees;
        _preview.Degrees = degrees;
        _label.Text = Loc.GetString("wg-crayon-rotation", ("degrees", degrees));
    }

    /// <summary>Draws the selected drawing, turned.</summary>
    private sealed class Preview : Control
    {
        public Func<(Texture? Texture, Color Color)>? Drawing;
        public int Degrees;

        protected override void Draw(DrawingHandleScreen handle)
        {
            if (Drawing?.Invoke() is not { Texture: { } texture } drawing)
                return;

            // Two thirds of the box, so a drawing turned by 45 degrees still fits in it.
            var half = PixelSize / 3f;
            var old = handle.GetTransform();
            var turn = Matrix3x2.CreateRotation(MathF.PI * Degrees / 180f) *
                       Matrix3x2.CreateTranslation(PixelSize / 2f);
            handle.SetTransform(turn * old);
            handle.DrawTextureRect(texture, new UIBox2(-half, half), drawing.Color);
            handle.SetTransform(old);
        }
    }
}
