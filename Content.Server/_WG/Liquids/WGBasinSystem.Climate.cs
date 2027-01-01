using Content.Shared.Atmos;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Liquids;

public sealed partial class WGBasinSystem
{
    private const int ClimateSeconds = 5;
    private static readonly TimeSpan ClimateInterval = TimeSpan.FromSeconds(ClimateSeconds);
    private const float VacuumPressure = 5f;
    private const int LeakPerSecond = 50;
    private readonly HashSet<WGBasin> _climatePools = new();
    private readonly HashSet<Vector2i> _outlets = new();

    /// <summary>A little contamination still allows ice. A two-degree thaw margin prevents rapid cycling.</summary>
    private static bool IsFrozen(WGBasin basin)
    {
        var mix = basin.Mix;
        return mix.Volume > 0 && mix.Temperature <= Atmospherics.T0C + (basin.Frozen ? 2f : 0f) &&
               mix.GetTotalPrototypeQuantity("Water") >= mix.Volume * 0.9f;
    }

    /// <summary>Sample the exposed surface once per interval, without waking resting atmos tiles.</summary>
    internal void ExchangeHeat(Entity<MapGridComponent> grid, WGBasinGridComponent state, EntityUid map, TimeSpan now)
    {
        _climatePools.UnionWith(state.Cells.Values);
        var flood = CompOrNull<WGFloodComponent>(grid);
        foreach (var basin in _climatePools)
        {
            // Never charge a fresh fill for a full interval on the first global tick.
            if (now < basin.NextClimate)
                continue;
            basin.NextClimate = now + ClimateInterval;
            _outlets.Clear();
            var airCells = 0;
            var vacuum = 0;
            var temperature = 0d;
            var level = basin.Level.Surface(basin.Mix.Volume);
            foreach (var (cell, depth) in basin.Beds)
            {
                if (depth + 1000d * level <= 0)
                    continue;

                if (state.Breaches.Count > 0)
                {
                    foreach (var dir in Neighbours)
                    {
                        if (state.Breaches.Contains(cell + dir))
                            _outlets.Add(cell + dir);
                    }
                }

                if (flood?.Water.ContainsKey(cell) == true || _air.GetTileMixture(grid.Owner, map, cell) is not { } air)
                    continue;

                if (air.Pressure < VacuumPressure)
                    vacuum++;
                else
                {
                    temperature += air.Temperature;
                    airCells++;
                }
            }

            var mix = basin.Mix;
            var volume = mix.Volume;
            var before = mix.Temperature;
            if (!basin.Frozen && _outlets.Count > 0)
                mix.RemoveSolution(FixedPoint2.New(LeakPerSecond * ClimateSeconds * _outlets.Count));

            if (airCells > 0)
            {
                var delta = (float) (temperature / airCells) - before;
                if (Math.Abs(delta) >= 0.1f)
                    mix.Temperature += Math.Clamp(delta * 0.12f, -4f, 4f) * airCells / (airCells + vacuum);
            }
            if (!basin.Frozen && vacuum > 0 && mix.Volume > 0)
                Evaporate(mix, vacuum);

            if (before == mix.Temperature && volume == mix.Volume)
                continue;

            _solutions.UpdateChemicals(basin.Holder);
            if (mix.Volume != volume || IsFrozen(basin) != basin.Frozen)
                Settle(grid, state, basin);
        }
        _climatePools.Clear();
    }

    /// <summary>Lose only volatile constituents. Lower boiling points and faster puddle evaporation increase loss.</summary>
    private void Evaporate(Solution mix, int area)
    {
        var volume = mix.Volume.Float();
        var heatCapacity = mix.GetHeatCapacity(_proto);
        var celsius = mix.Temperature - Atmospherics.T0C;
        for (var i = mix.Contents.Count - 1; i >= 0; i--)
        {
            var (id, amount) = mix.Contents[i];
            var reagent = _proto.Index<ReagentPrototype>(id.Prototype);
            var rate = reagent.EvaporationSpeed.Float() * 4f;
            if (reagent.BoilingPoint is { } boiling)
                rate = Math.Max(rate, Math.Clamp((celsius + 120f - boiling) / 40f, 0f, 3f));
            if (rate <= 0f)
                continue;

            var loss = rate * ClimateSeconds * area * (amount.Float() / volume);
            mix.RemoveReagent(id, FixedPoint2.New(Math.Min(amount.Float(), loss)));
        }

        // Gameplay-scale latent heat. No vapor entities or gas injection in vacuum.
        var lost = volume - mix.Volume.Float();
        if (lost > 0 && heatCapacity > 0 && mix.Volume > 0)
            mix.Temperature = Math.Max(2.7f, mix.Temperature - 350f * lost / heatCapacity);
    }
}
