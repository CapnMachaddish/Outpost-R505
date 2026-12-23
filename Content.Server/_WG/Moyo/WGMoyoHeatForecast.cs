namespace Content.Server._WG.Moyo;

/// <summary>
/// Where a Moyo's skin is heading if nothing changes: the body's regulator, the air through what it wears, the vent and
/// whatever cools it, stepped a second at a time as the systems themselves run. Filled in by WGMoyoFeelSystem.
/// </summary>
public record struct WGMoyoHeatForecast
{
    /// <summary>The skin now, the body's normal temperature and the line where it burns, in kelvin.</summary>
    public float Skin;
    public float Normal;
    public float Limit;

    /// <summary>Joules that warm the body by a kelvin.</summary>
    public float Capacity;

    /// <summary>The regulator: heat made less heat radiated, and what it can shed or add, in joules a second.</summary>
    public float Metabolism;
    public float Implicit;
    public float Sweat;
    public float Shiver;

    /// <summary>Kelvin from normal at which sweating and shivering start.</summary>
    public float Band;

    /// <summary>Heat from running where it cannot leave, in joules a second.</summary>
    public float Running;

    /// <summary>The air's temperature in kelvin, and the joules a second it trades with bare skin per kelvin between them.</summary>
    public float Air;
    public float AirPull;

    /// <summary>The share of the air's heat that gets in, and of the body's own that gets out when it is over normal or not.</summary>
    public float ShareIn;
    public float ShareOut;
    public float ShareOutCool;

    /// <summary>The vent: the most it sheds into cooler air in joules a second, and the line it works above.</summary>
    public float VentWatts;
    public float VentLine;

    /// <summary>A suit's water: one budget in joules a second for heat coming in and heat over the cooling line.</summary>
    public float WaterWatts;
    public bool WaterBlocks;

    /// <summary>A cooling field: incoming heat it holds off, the share it lets by, and what it takes out of the body.</summary>
    public float FieldBlock;
    public float FieldPass;
    public float FieldWatts;

    /// <summary>The temperature the water and the field cool the body to.</summary>
    public float CoolLine;

    /// <summary>What a sealed membrane radiates of the heat over normal, in joules a second.</summary>
    public float RadiatedWatts;

    /// <summary>Seconds until the skin reaches the burn line, 0 if it is there, or null if it is not within the horizon.</summary>
    public readonly float? SecondsToBurn(int horizon)
    {
        var skin = Skin;
        for (var second = 0; second <= horizon; second++)
        {
            if (skin >= Limit)
                return second;

            skin = Next(skin);
        }

        return null;
    }

    /// <summary>The skin a second later.</summary>
    public readonly float Next(float skin)
    {
        if (Capacity <= 0f)
            return skin;

        // ThermalRegulatorSystem
        var over = (skin - Normal) * Capacity;
        skin += (Metabolism + Running + (over > 0f ? -MathF.Min(over, Implicit) : MathF.Min(-over, Implicit))) / Capacity;
        over = (skin - Normal) * Capacity;
        if (MathF.Abs(skin - Normal) >= Band)
            skin += (over > 0f ? -MathF.Min(over, Sweat) : MathF.Min(-over, Shiver)) / Capacity;

        // TemperatureSystem's exchange with the air
        var water = WaterWatts;
        var heat = (Air - skin) * AirPull;
        if (heat > 0f)
        {
            heat *= ShareIn;
            if (WaterBlocks)
            {
                var taken = MathF.Min(heat, water);
                water -= taken;
                heat -= taken;
            }

            heat -= MathF.Min(heat * (1f - FieldPass), FieldBlock);
        }
        else
        {
            heat *= skin > Normal ? ShareOut : ShareOutCool;
        }

        skin += heat / Capacity;

        // The vent, what the body wears, and the membrane
        if (Air < skin)
            skin = Shed(skin, VentLine, VentWatts * ShareOut);
        skin = Shed(skin, CoolLine, water + FieldWatts);
        return Shed(skin, Normal, RadiatedWatts);
    }

    private readonly float Shed(float skin, float line, float watts)
    {
        return skin <= line ? skin : skin - MathF.Min((skin - line) * Capacity, watts) / Capacity;
    }
}