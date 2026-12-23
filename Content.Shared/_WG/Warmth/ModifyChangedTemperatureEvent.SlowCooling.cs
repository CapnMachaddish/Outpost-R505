namespace Content.Shared.Temperature;

public sealed partial class ModifyChangedTemperatureEvent
{
    /// <summary>The strongest <see cref="SlowCooling"/> applied so far.</summary>
    private float _slowest = 1f;

    /// <summary>
    /// Slows the heat the body loses, for something in the body itself such as a trait or basking. Only the strongest of
    /// these counts, whichever comes first; clothes, fur and wet stay on top. Does nothing to a body that is warming.
    /// </summary>
    public void SlowCooling(float coefficient)
    {
        if (TemperatureDelta >= 0f || coefficient <= 0f || coefficient >= _slowest)
            return;

        TemperatureDelta *= coefficient / _slowest;
        _slowest = coefficient;
    }
}
