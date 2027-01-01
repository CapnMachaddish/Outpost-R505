using Content.Server.Temperature.Components;
using Content.Shared._WG.Performance;
using Robust.Shared.Timing;

namespace Content.Server.Temperature.Systems;

/// <summary>
/// Files each entity whose temperature changed under its own tick of the damage interval, so heat and cold damage is
/// still dealt at most once an interval but not to everyone on the same tick.
/// </summary>
public sealed partial class TemperatureSystem
{
    [Dependency] private IGameTiming _wgTiming = default!;

    private HashSet<Entity<TemperatureComponent>>[] _wgDamageDue = Array.Empty<HashSet<Entity<TemperatureComponent>>>();
    private readonly List<Entity<TemperatureComponent>> _wgDamageNow = new();

    private void WGEnqueueDamage(Entity<TemperatureComponent> temperature)
    {
        var slots = WGDamageSlots();
        slots[(int) ((uint) temperature.Owner.Id % (uint) slots.Length)].Add(temperature);
    }

    /// <summary>The entities whose turn it is, taken off the list; a change while they are handled waits for the next turn.</summary>
    private List<Entity<TemperatureComponent>> WGTakeDamageDue()
    {
        var slots = WGDamageSlots();
        var due = slots[(int) (_wgTiming.CurTick.Value % (uint) slots.Length)];
        _wgDamageNow.Clear();
        _wgDamageNow.AddRange(due);
        due.Clear();
        return _wgDamageNow;
    }

    /// <summary>One set for each tick of the interval, refiled when the tick rate or the interval changes.</summary>
    private HashSet<Entity<TemperatureComponent>>[] WGDamageSlots()
    {
        var period = WGTickSpread.Period(_wgTiming, UpdateInterval);
        if (_wgDamageDue.Length == period)
            return _wgDamageDue;

        var old = _wgDamageDue;
        _wgDamageDue = new HashSet<Entity<TemperatureComponent>>[period];
        for (var i = 0; i < period; i++)
        {
            _wgDamageDue[i] = new HashSet<Entity<TemperatureComponent>>();
        }

        foreach (var slot in old)
        {
            foreach (var temperature in slot)
            {
                _wgDamageDue[(int) ((uint) temperature.Owner.Id % (uint) period)].Add(temperature);
            }
        }

        return _wgDamageDue;
    }
}
