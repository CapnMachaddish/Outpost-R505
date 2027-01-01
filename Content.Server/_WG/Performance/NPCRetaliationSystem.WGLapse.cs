using Robust.Shared.Timing;

namespace Content.Server.NPC.Systems;

public sealed partial class NPCRetaliationSystem
{
    private const uint WGLapseTicks = 8;

    /// <summary>
    /// Whether expired grudges are dropped this tick. Whatever removes the memories must do it on the same tick, after
    /// this system, or the hostility they caused is never dropped.
    /// </summary>
    public static bool WGLapseTick(IGameTiming timing)
    {
        return timing.CurTick.Value % WGLapseTicks == 0;
    }
}
