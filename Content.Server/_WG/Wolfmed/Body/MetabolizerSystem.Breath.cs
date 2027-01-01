using Content.Shared.Body.Components;
using Content.Shared.Body.Prototypes;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Server.Body.Systems;

public sealed partial class MetabolizerSystem
{
    private static readonly ProtoId<MetabolismGroupPrototype> WGGasGroup = "Gas";

    /// <summary>
    /// A gas in a lung, which takes in every gas of a breath past the organ's reagent cap: the lung is emptied at the
    /// next exhale, so a gas it skipped is lost with the breath. Harpy lungs tick once a breath, and a fourth gas such as
    /// a trace of smoke cost them a quarter of their breaths.
    /// </summary>
    private bool WGBreathedGas(EntityUid organ, ReagentPrototype reagent) =>
        reagent.Metabolisms?.ContainsKey(WGGasGroup) == true && HasComp<LungComponent>(organ);
}
