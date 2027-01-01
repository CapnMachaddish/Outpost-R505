using Robust.Shared.Serialization;

namespace Content.Shared.Eye
{
    [Flags]
    [FlagsFor(typeof(VisibilityMaskLayer))]
    public enum VisibilityFlags : int
    {
        None = 0,
        Normal = 1 << 0,
        Ghost = 1 << 1, // Observers and revenants.
        Subfloor = 1 << 2, // Pipes, disposal chutes, cables etc. while hidden under tiles. Can be revealed with a t-ray.
        Admin = 1 << 3, // Reserved for admins in stealth mode and admin tools.
        NullSpace = 1 << 4, // WOLFGATE(Species): ported from HardLight/Starlight, for Shadekin dark phasing
        Xeno = 1 << 5, // WOLFGATE(Xenonids): things only xenos see
        WGAiUnseen = 1 << 6, // WOLFGATE(AiSight): people no camera shows; every player's eye takes it but an AI's
        WGAiFar = 1 << 7, // WOLFGATE(AiSight): people away from an AI core without an eye; every eye takes it but that AI's
    }
}
