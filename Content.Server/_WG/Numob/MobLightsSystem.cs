using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Light.Components;
using Content.Shared.NPC;
using Content.Shared.Toggleable;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Switches a mob's lights through the player's own toggle action: off while it lurks, on while it searches or has
/// just lost its hostile and its spot is dark without them. Otherwise the lights stay as they are.
/// </summary>
public sealed partial class MobLightsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobLurkSystem _lurk = default!;
    [Dependency] private MobSearchSystem _search = default!;

    private static readonly string[] LightSlots = { "head", "belt", "outerClothing" };

    private readonly List<Entity<HandheldLightComponent>> _lights = new();

    public override void Update(float frameTime)
    {
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ActiveNPCComponent, MobLightsComponent, MobSensesComponent>();
        while (query.MoveNext(out var uid, out _, out var comp, out var senses))
        {
            if (now < comp.NextCheck)
                continue;

            comp.NextCheck = now + _ai.Pace(uid, TimeSpan.FromSeconds(comp.CheckInterval));
            if (!FindLights(uid))
                continue;

            if (_lurk.ShouldLurk(uid))
            {
                SwitchAll(uid, false);
                continue;
            }

            var searching = senses.Hostile == null
                && (senses.LostAt > TimeSpan.Zero && now - senses.LostAt <= TimeSpan.FromSeconds(comp.LostLight)
                    || TryComp<MobSearchComponent>(uid, out var search) && _search.TryGetSearch((uid, search), out _));
            // Searching or not, a mob in the dark switches on what light it has, as a player would.
            if (!AnyOn() && _senses.LightAt(uid, senses.LightRange, true, now, senses.WellLit) < senses.WellLit)
                SwitchAll(uid, true);
        }
    }

    /// <summary>Gathers the lights the mob wears or holds. False when it has none.</summary>
    private bool FindLights(EntityUid uid)
    {
        _lights.Clear();
        foreach (var slot in LightSlots)
        {
            if (_inventory.TryGetSlotEntity(uid, slot, out var item))
                AddLight(item.Value);
        }

        foreach (var held in _hands.EnumerateHeld(uid))
        {
            AddLight(held);
        }

        return _lights.Count > 0;
    }

    private void AddLight(EntityUid item)
    {
        if (TryComp<HandheldLightComponent>(item, out var light))
            _lights.Add((item, light));
    }

    private bool AnyOn()
    {
        foreach (var light in _lights)
        {
            if (light.Comp.Activated)
                return true;
        }

        return false;
    }

    /// <summary>Presses the toggle of every light not already in the wanted state, as a player's hotbar does.</summary>
    private void SwitchAll(EntityUid uid, bool on)
    {
        foreach (var light in _lights)
        {
            if (light.Comp.Activated == on)
                continue;

            RaiseLocalEvent(light, new ToggleActionEvent { Performer = uid });
        }
    }
}
