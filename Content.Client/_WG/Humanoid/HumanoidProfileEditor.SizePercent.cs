using System.Globalization;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

/// <summary>A typed percentage beside the height, width and density sliders, kept in step with them both ways.</summary>
public sealed partial class HumanoidProfileEditor
{
    private void InitializeSizePercent()
    {
        UpdateSizeControls(null);
        BindPercent(HeightSlider, HeightPercent);
        BindPercent(WidthSlider, WidthPercent);
        BindPercent(DensitySlider, DensityPercent);
        DensitySlider.OnValueChanged += args => SetDensity(args.Value);
        DensityResetButton.OnPressed += _ => SetDensity(1f);
    }

    private void SetDensity(float density)
    {
        density = WGBodyDensity.Validate(density);
        if (Profile == null || Profile.Density == density)
            return;

        Profile = Profile.WithDensity(density);
        SetDirty();
        UpdateBodyRigStats();
    }

    /// <summary>Set both controls together so a range change cannot overwrite a newly loaded profile.</summary>
    private (float Width, float Height) UpdateSizeControls(BodyRigData? rig, bool customBody = false)
    {
        var appearance = Profile?.Appearance;
        var frame = CharacterFrame.For(rig, customBody ? null : appearance);
        var scale = CharacterScale.Clamp(appearance?.Width ?? WidthSlider.Value, appearance?.Height ?? HeightSlider.Value, frame);
        var range = CharacterScale.WidthRange(scale.Height, frame.Width);
        SetRange(HeightSlider, HeightPercent, CharacterScale.Minimum, CharacterScale.MaxHeight(frame), scale.Height);
        SetRange(WidthSlider, WidthPercent, range.Min, range.Max, scale.Width);
        SetRange(DensitySlider, DensityPercent, WGBodyDensity.Minimum, WGBodyDensity.Maximum, WGBodyDensity.Validate(Profile?.Density ?? 1f));

        if (Profile != null && appearance != null && (appearance.Width, appearance.Height) != scale)
            Profile = Profile.WithCharacterAppearance(appearance.WithHeight(scale.Height).WithWidth(scale.Width));

        return scale;
    }

    /// <summary>Expand first so tightening the bounds never fires a second profile change.</summary>
    private static void SetRange(Slider slider, LineEdit edit, float min, float max, float value)
    {
        if (slider.Value < min || slider.Value > max)
        {
            slider.MinValue = Math.Min(slider.MinValue, min);
            slider.MaxValue = Math.Max(slider.MaxValue, max);
            slider.SetValueWithoutEvent(value);
        }

        // Reposition the thumb after changing the range, even if the value is unchanged.
        slider.MinValue = min;
        slider.MaxValue = max;
        slider.SetValueWithoutEvent(value);
        edit.Text = Percent(value);
    }

    private static void BindPercent(Slider slider, LineEdit edit)
    {
        edit.OnTextEntered += _ => Apply(slider, edit);
        edit.OnFocusExit += _ => Apply(slider, edit);
    }

    /// <summary>Round typed percentages and let the slider enforce its current range.</summary>
    private static void Apply(Slider slider, LineEdit edit)
    {
        var text = edit.Text.Trim().TrimEnd('%').Trim();
        if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var percent) && float.IsFinite(percent))
            slider.Value = MathF.Round(percent) / 100f;

        edit.Text = Percent(slider.Value);
    }

    private static string Percent(float value)
    {
        return MathF.Round(value * 100f).ToString(CultureInfo.InvariantCulture);
    }
}
