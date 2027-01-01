using Content.Shared._Common.Consent;
using Robust.Shared.Prototypes;

namespace Content.Shared.Chemistry.Reagent;

public sealed partial class ReagentPrototype
{
    /// <summary>
    /// Set on an adult drug or drink: the Fluent message with its real name and, in <c>.desc</c>, its description. None of
    /// its effects apply to a body GenitalConsentSystem.CanAffect refuses.
    /// </summary>
    [DataField]
    public LocId? WgAdult { get; private set; }

    /// <summary>
    /// A consent toggle its real name needs besides Adult content. Such a drug has its own say in whom it affects, so its
    /// other effects apply to everyone.
    /// </summary>
    [DataField]
    public ProtoId<ConsentTogglePrototype>? WgAdultToggle { get; private set; }
}
