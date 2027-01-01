using Content.Shared._WG.Liquids;
using Content.Shared.Maps;

namespace Content.Server._CE.ZLevels.Core;

/// <summary>Lets a hull glide over water deep enough to float in, unless it is docked to a pier.</summary>
public sealed partial class CEZLevelsSystem
{
    /// <summary>
    /// Grip on a hull docked to the ground it floats over, as much as water tiles give anything else. A planet's ground
    /// has no physics body to weld the ship to, so without this it would drift off its open dock.
    /// </summary>
    private const float WgMooredGrip = 0.4f;

    /// <summary>Whether the sample being taken touched water deep enough to float in.</summary>
    private bool _wgSampledDeepWater;

    /// <summary>A terrain tile's grip on a hull: its friction, or none where the hull floats.</summary>
    private float WgTileGrip(ContentTileDefinition tile)
    {
        if (tile.WGLiquidDepth < WGSwimming.MinimumDepth)
            return tile.Friction;

        _wgSampledDeepWater = true;
        return 0f;
    }

    /// <summary>A fresh ground sample, with the grip that holds a docked hull in place.</summary>
    private (float Grip, bool Contact) WgFloatingSample(EntityUid grid)
    {
        _wgSampledDeepWater = false;
        var sample = ComputeGroundSample(grid);
        if (_wgSampledDeepWater && sample.Grip < WgMooredGrip && WgDockedToGround(grid))
            sample.Grip = WgMooredGrip;

        return sample;
    }

    /// <summary>Whether one of a hull's ports is docked to a port built on the ground under it.</summary>
    private bool WgDockedToGround(EntityUid hull)
    {
        var map = Transform(hull).MapUid;
        foreach (var dock in _dockSystem.GetDocks(hull))
        {
            if (dock.Comp.DockedWith is { } other && Transform(other).GridUid == map)
                return true;
        }

        return false;
    }
}
