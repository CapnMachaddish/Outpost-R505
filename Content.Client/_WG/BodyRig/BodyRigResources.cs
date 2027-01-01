using Robust.Shared.Utility;

namespace Content.Client._WG.BodyRig;

/// <summary>
/// The names of the sprites made for custom bodies. There are no files under them: each sprite is made from a picture in
/// memory by <see cref="MadeSprites.WGMadeSprites"/>.
/// </summary>
public static class BodyRigResources
{
    private static readonly ResPath Prefix = ResPath.Root / "WGBodyRig";

    /// <summary>
    /// Maps that move nothing, which do ship. Displacement layers load them by path before they get a body's own.
    /// </summary>
    public static readonly ResPath PlainMaps = new("/Textures/_WG/BodyRig/plain_maps.rsi");

    public static ResPath PathFor(string name)
    {
        return Prefix / $"{name}.rsi";
    }
}