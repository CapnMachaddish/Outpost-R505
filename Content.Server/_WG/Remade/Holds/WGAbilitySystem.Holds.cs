using Content.Server._WG.Remade.Holds;
using Content.Server._WG.Remade.Pack;
using Content.Shared.Popups;
using Robust.Shared.Player;

namespace Content.Server._WG.Remade.Abilities;

/// <summary>What the abilities that grab, cling and stagger use.</summary>
public sealed partial class WGAbilitySystem
{
    [Dependency] private WGRemadeHoldSystem _holds = default!;
    [Dependency] private WGRemadeStalkSystem _stalk = default!;

    public WGRemadeHoldSystem Holds => _holds;

    /// <summary>Slows someone for a moment and jolts their view, where a knockdown would have floored them.</summary>
    public void Stagger(EntityUid uid, float seconds, float slow)
    {
        if (seconds <= 0f)
            return;

        _holds.Stagger(uid, seconds, slow);
        _jitter.DoJitter(uid, TimeSpan.FromSeconds(Math.Min(seconds, 1f)), true, 8f, 10f, true);
    }

    /// <summary>One line for the target and another for everyone else who can see them.</summary>
    public void PopupSplit(string self, string others, EntityUid target)
    {
        _popup.PopupEntity(self, target, target, PopupType.LargeCaution);
        _popup.PopupEntity(others, target, Filter.PvsExcept(target), true, PopupType.MediumCaution);
    }
}
