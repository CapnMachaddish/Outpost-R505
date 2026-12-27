namespace Content.Server.Worldgen.Systems;

public sealed partial class WorldControllerSystem
{
    /// <summary>The part of the sweep the next tick runs; 0 waits for the next sweep, which starts in Update.</summary>
    private int _wgSweepPart;

    /// <summary>Runs the next part of a sweep that has begun. False when none is under way.</summary>
    private bool WGContinueSweep()
    {
        switch (_wgSweepPart)
        {
            case 1:
                _wgSweepPart = 2;
                WGCollectPlayerChunks();
                return true;
            case 2:
                _wgSweepPart = 3;
                WGUnloadChunks();
                return true;
            case 3:
                _wgSweepPart = 0;
                WGLoadChunks();
                return true;
            default:
                return false;
        }
    }
}
