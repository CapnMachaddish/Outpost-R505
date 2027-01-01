using Content.Server._WG.BloodChemistry;
using Content.Server._WG.MeridianTraits.Hemophage;
using Content.Shared.FixedPoint;

namespace Content.Server.Medical;

public sealed partial class HealingSystem
{
    [Dependency] private WGHemophageSystem _wgHemophage = default!;

    /// <summary>
    /// Puts a pack's universal globin into a hemophage's pool at its full worth, with its nausea. False for anyone else.
    /// The only healing item that restores blood is the universal globin pack.
    /// </summary>
    private bool WgHemophageTakesBlood(EntityUid uid, FixedPoint2 amount) =>
        _wgHemophage.TryGiveBlood(uid, amount, WGBloodChemistrySystem.UniversalGlobin.Id);

    /// <summary>Whether a hemophage still has room for blood past a full bloodstream.</summary>
    private bool WgHemophageHasRoom(EntityUid uid) => _wgHemophage.BloodRoom(uid) > FixedPoint2.Zero;
}
