namespace Content.Client._WG.QuickSignals;

/// <summary>Where a locating signal came from, as the radars of the player who received it mark it.</summary>
public sealed class WGQuickSignalMark
{
    /// <summary>Seconds a mark stays on the radar. The place is where the sender was, not where they are.</summary>
    public const float Lifetime = 90f;

    private const float FadeTime = 10f;

    public string Signal = string.Empty;

    /// <inheritdoc cref="Content.Shared._WG.QuickSignals.WGQuickSignalEvent.Source"/>
    public int Source;

    /// <summary>The signal and who sent it, as the notice names them.</summary>
    public string Label = string.Empty;

    public Color Color = Color.White;
    public System.Numerics.Vector2 Position;
    public NetEntity Map;

    /// <summary>Seconds since the signal came in.</summary>
    public float Age;

    /// <summary>Fades the mark out over the end of its time.</summary>
    public float Alpha => Math.Clamp((Lifetime - Age) / FadeTime, 0f, 1f);

    /// <summary>0 to 1 and back once a second, for the ring's beat.</summary>
    public float Pulse => (MathF.Sin(Age * MathF.Tau) + 1f) / 2f;
}
