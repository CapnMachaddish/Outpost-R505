using Content.Shared._Common.Consent;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.CorticalBorer;

/// <summary>
/// Lets players refuse cortical borers through the consent menu, and keeps borers out of synthetic brains.
/// </summary>
public sealed partial class BorerEntryConsentSystem : EntitySystem
{
    [Dependency] private SharedConsentSystem _consent = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedWGIntoxicationSystem _intoxication = default!;

    /// <summary>Consent toggle that allows borers to enter.</summary>
    public static readonly ProtoId<ConsentTogglePrototype> Toggle = "WGCorticalBorerEntry";

    /// <summary>
    /// Whether the target lets a borer in: it consents and its brain is organic (#1068). Tells the borer when it can't.
    /// </summary>
    public bool Allows(EntityUid borer, EntityUid target)
    {
        var identity = Identity.Entity(target, EntityManager);
        if (_intoxication.IsNeurowareHost(target))
        {
            _popup.PopupEntity(Loc.GetString("wg-cortical-borer-synthetic-brain", ("target", identity)),
                borer, borer, PopupType.Medium);
            return false;
        }

        if (_consent.HasConsent(target, Toggle))
            return true;

        _popup.PopupEntity(Loc.GetString("wg-cortical-borer-no-consent", ("target", identity)),
            borer, borer, PopupType.Medium);
        return false;
    }
}
