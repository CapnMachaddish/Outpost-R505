using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._WG.TitleScreen;

/// <summary>The title screen's soft light: a halo round a box or a label's letters, and the slow breath both follow.</summary>
public static class WGGlow
{
    /// <summary>Most rings a halo is drawn in; more would cost rectangles without looking smoother.</summary>
    private const int MaxRings = 12;

    /// <summary>How far a label's light reaches past its letters, in UI units.</summary>
    private const float LetterReach = 2f;

    /// <summary>Whether the player has asked for things to hold still.</summary>
    public static bool Still(IConfigurationManager cfg) => cfg.GetCVar(CCVars.ReducedMotion);

    /// <summary>A slow swell between <paramref name="low"/> and 1, lowest at 0 seconds and brightest half a period in.</summary>
    public static float Breath(float seconds, float period, float low)
    {
        var swell = 0.5f - 0.5f * MathF.Cos(seconds / period * MathF.Tau);
        return low + (1f - low) * swell;
    }

    /// <summary>Moves <paramref name="value"/> towards <paramref name="target"/> at <paramref name="perSecond"/>, stopping there.</summary>
    public static float Approach(float value, float target, float perSecond, float seconds)
    {
        var step = perSecond * seconds;
        return value < target ? MathF.Min(target, value + step) : MathF.Max(target, value - step);
    }

    /// <summary>A halo of rings outside <paramref name="box"/>, fading out over <paramref name="reach"/> pixels.</summary>
    /// <remarks>The inside is left alone, so a see-through box doesn't fill up with the colour.</remarks>
    public static void Halo(DrawingHandleScreen handle, UIBox2 box, Color colour, float strength, float reach)
    {
        if (strength <= 0.002f || reach < 1f)
            return;

        var rings = Math.Min(MaxRings, (int) MathF.Ceiling(reach));
        var width = reach / rings;
        for (var i = 0; i < rings; i++)
        {
            var left = 1f - (i + 0.5f) / rings;
            var shade = colour.WithAlpha(colour.A * strength * left * left);
            var near = width * i;
            var far = width * (i + 1);
            handle.DrawRect(new UIBox2(box.Left - far, box.Top - far, box.Right + far, box.Top - near), shade);
            handle.DrawRect(new UIBox2(box.Left - far, box.Bottom + near, box.Right + far, box.Bottom + far), shade);
            handle.DrawRect(new UIBox2(box.Left - far, box.Top - near, box.Left - near, box.Bottom + near), shade);
            handle.DrawRect(new UIBox2(box.Right + near, box.Top - near, box.Right + far, box.Bottom + near), shade);
        }
    }

    /// <summary>Lights the edges of a label's letters, or hands them back to the stylesheet at no strength.</summary>
    public static void Letters(Label label, Color colour, float strength)
    {
        if (strength <= 0.002f)
        {
            label.OutlineThicknessOverride = null;
            label.OutlineColorOverride = null;
            return;
        }

        label.OutlineThicknessOverride = LetterReach;
        label.OutlineColorOverride = colour.WithAlpha(colour.A * strength);
    }
}
