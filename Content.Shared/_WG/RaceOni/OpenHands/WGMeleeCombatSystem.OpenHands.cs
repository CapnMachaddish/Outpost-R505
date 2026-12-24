using Content.Shared._WG.RaceOni.OpenHands;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.MeleeCombat;

/// <summary>Two empty hands that were taught something: what the heavy attack key does with them, and the stance they are in.</summary>
public sealed partial class WGMeleeCombatSystem
{
    [Dependency] private WGOpenHandsSystem _openHands = default!;

    /// <summary>Whether a body's bare hands wind up a heavy blow now, where others shove.</summary>
    public bool FistsWindUp(EntityUid uid)
    {
        return HasComp<WGMeleeCombatantComponent>(uid) && CurrentMode(uid, uid).BareHanded;
    }

    /// <summary>
    /// The school a body stands in now, for all to see: in combat mode, on its feet, with both hands empty. Null for none
    /// and while it is still changing.
    /// </summary>
    public WGMeleeModePrototype? Stance(EntityUid uid)
    {
        if (!TryComp<WGHandSchoolsComponent>(uid, out var schools) || _timing.CurTime < schools.ReadyAt || !CanFight(uid))
            return null;

        var mode = CurrentMode(uid, uid);
        return mode.BareHanded ? mode : null;
    }

    /// <summary>Whoever a body has in its grip, if anyone.</summary>
    public EntityUid? Held(EntityUid uid)
    {
        return CompOrNull<PullerComponent>(uid)?.Pulling;
    }

    /// <summary>
    /// Whether a body is in a fight: in combat mode, or it spent stamina on a move within the last few seconds. The
    /// strong moves leave everyone else alone.
    /// </summary>
    public bool IsFighting(EntityUid uid)
    {
        return _combatMode.IsInCombatMode(uid) || TryComp<WGMeleeCombatantComponent>(uid, out var combatant)
            && combatant.LastExertion > TimeSpan.Zero && _timing.CurTime - combatant.LastExertion < FightMemory;
    }

    private static readonly TimeSpan FightMemory = TimeSpan.FromSeconds(5);

    /// <summary>Puts a body's bare hands in one of the modes it knows, without the wait.</summary>
    public bool SetFistMode(EntityUid uid, ProtoId<WGMeleeModePrototype> mode)
    {
        var modes = GetModes(uid, uid);
        for (var i = 0; i < modes.Count; i++)
        {
            if (modes[i] != mode)
                continue;

            var own = EnsureComp<WGMeleeModesComponent>(uid);
            own.Index = i;
            Dirty(uid, own);
            return true;
        }

        return false;
    }

    /// <summary>A new stance takes a moment to settle into.</summary>
    private void ChangeStance(EntityUid uid)
    {
        if (!TryComp<WGHandSchoolsComponent>(uid, out var schools))
            return;

        schools.ReadyAt = _timing.CurTime + schools.ChangeTime;
        Dirty(uid, schools);
    }

    /// <summary>Whether the heavy blow of a body's stance can begin. Says why not to the one who tried.</summary>
    private bool CanUseSchool(EntityUid uid)
    {
        if (!TryComp<WGHandSchoolsComponent>(uid, out var schools))
            return true;

        if (_timing.CurTime < schools.ReadyAt)
        {
            NotReady(uid);
            return false;
        }

        if (CurrentMode(uid, uid).ThrowDistance <= 0f || Held(uid) != null)
            return true;

        _popup.PopupClient(Loc.GetString("wg-melee-no-grip"), uid, uid, PopupType.Small);
        return false;
    }

    /// <summary>The first of a weapon's modes that doesn't take two empty hands.</summary>
    private WGMeleeModePrototype OrdinaryMode(IReadOnlyList<ProtoId<WGMeleeModePrototype>> modes)
    {
        foreach (var id in modes)
        {
            if (_proto.TryIndex(id, out var mode) && !mode.BareHanded)
                return mode;
        }

        return NoMode;
    }
}
