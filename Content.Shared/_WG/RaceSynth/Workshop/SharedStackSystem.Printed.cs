using Content.Shared._WG.RaceSynth.Workshop;

namespace Content.Shared.Stacks;

public abstract partial class SharedStackSystem
{
    /// <summary>
    /// Whether two stacks have to stay apart: one a Synth printed and one it didn't. Merged, what can't be sold would be
    /// sold with the rest.
    /// </summary>
    private bool WgKeptApart(EntityUid one, EntityUid other) =>
        HasComp<WGSynthPrintedComponent>(one) != HasComp<WGSynthPrintedComponent>(other);
}
