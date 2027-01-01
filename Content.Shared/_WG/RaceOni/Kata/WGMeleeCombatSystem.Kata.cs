using Content.Shared._WG.RaceOni.Kata;

namespace Content.Shared._WG.MeleeCombat;

/// <summary>Tells the kata of every move made with bare hands.</summary>
public sealed partial class WGMeleeCombatSystem
{
    [Dependency] private WGKataSystem _kata = default!;

    /// <summary>A light blow of the fists that ends a kata does nothing else. It is free, as one that lands is.</summary>
    private bool KataTakesBlow(EntityUid attacker, EntityUid target, EntityUid weapon, bool heavy)
    {
        if (heavy || weapon != attacker || !_kata.TryFinish(attacker, WGKataStep.Light, target))
            return false;

        if (TryComp<WGMeleeCombatantComponent>(attacker, out var striker))
            striker.LightLanded = true;

        return true;
    }

    private void KataBlow(EntityUid attacker, EntityUid target, EntityUid weapon, bool heavy)
    {
        if (weapon == attacker)
            _kata.Step(attacker, heavy ? WGKataStep.Heavy : WGKataStep.Light, target);
        else
            _kata.Clear(attacker);
    }

    /// <summary>A dodge either ends a kata or is a step of one. They dodge all the same.</summary>
    private void KataDodge(EntityUid uid)
    {
        if (!_kata.TryFinish(uid, WGKataStep.Dodge))
            _kata.Step(uid, WGKataStep.Dodge);
    }
}
