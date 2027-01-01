using Content.Shared._WG.MarkingGlow;

namespace Content.Shared._WG.Genitals;

/// <summary>Which key of the character's glow list (<see cref="MarkingGlowRules"/>) makes an organ glow.</summary>
public static class GenitalGlow
{
    /// <summary>The key of an organ; null for the womb, which is never drawn.</summary>
    public static string? KeyOf(GenitalSlot slot)
    {
        return slot switch
        {
            GenitalSlot.Penis => MarkingGlowRules.Penis,
            GenitalSlot.Testicles => MarkingGlowRules.Testicles,
            GenitalSlot.Vagina => MarkingGlowRules.Vagina,
            GenitalSlot.Breasts => MarkingGlowRules.Breasts,
            _ => null,
        };
    }
}
