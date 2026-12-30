namespace Content.Server.Pinpointer;

public sealed partial class NavMapSystem
{
    /// <summary>
    /// Gives a ship the nav map an AI's plans are drawn from, if it has none. The ground of a planet gets none, as its map would
    /// cover the whole world.
    /// </summary>
    public void WGEnsurePlan(EntityUid grid)
    {
        if (!WgSkipsNavMap(grid))
            EnsureGridNavMap(grid);
    }
}
