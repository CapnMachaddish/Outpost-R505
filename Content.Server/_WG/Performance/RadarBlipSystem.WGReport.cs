using System.Numerics;
using Content.Shared._Mono.Radar;
using Robust.Shared.Physics.Components;

namespace Content.Server._Mono.Radar;

/// <summary>What a radar is sent of each blip, worked out once a tick however many radars ask.</summary>
public sealed partial class RadarBlipSystem
{
    private (BlipConfig Config, ushort Index)? _wgLastConfig;
    private (BlipConfig Config, ushort Index)? _wgLastGridConfig;

    /// <summary>Starts a new report.</summary>
    private void WGBeginReport()
    {
        _wgReported.Clear();
        _wgLastConfig = null;
        _wgLastGridConfig = null;
        WGClearParts();
    }

    /// <summary>Adds a blip to the report being built, or passes over a bolted one if the report leaves those out.</summary>
    private void WGAddBlip(in WGBlip blip, bool bolted)
    {
        var entry = blip.Entry;
        if (entry.SentAt != _wgTiming.CurTick)
        {
            entry.SentAt = _wgTiming.CurTick;
            WGWorkOut(entry);
        }

        if (entry.Bolted)
        {
            // One bolted down since the last sort waits for the next answer that looks at the bolted ones.
            if (bolted)
                WGNoteBolted(entry);
            return;
        }

        var config = WGConfigIndex(entry.Blip.Config, ref _wgLastConfig);
        ushort? gridConfig = entry.Xform.GridUid != null && entry.Blip.GridConfig is { } onGrid
            ? WGConfigIndex(onGrid, ref _wgLastGridConfig)
            : null;

        _tempBlipsCache.Add(new(entry.Net, entry.Coordinates, entry.Velocity, entry.Rotation, config, gridConfig));

        // Only missiles are looked up again, and they are never bolted down.
        if (!entry.Xform.Anchored)
            _wgReported.Add(entry.Uid);
    }

    /// <summary>
    /// Works out a blip's place, speed and heading, relative to the grid it is on. Something bolted to its grid is still
    /// on it, so the transform has all three already; <paramref name="bolted"/> off works them out in full anyway. A
    /// bolted blip gets a new stamp whenever anything sent of it changes.
    /// </summary>
    internal void WGWorkOut(WGEntry entry, bool bolted = true)
    {
        var xform = entry.Xform;
        var grid = xform.GridUid;
        if (!entry.Net.Valid)
            entry.Net = GetNetEntity(entry.Uid);

        entry.Bolted = bolted && xform.Anchored && grid == xform.ParentUid;
        if (entry.Bolted)
        {
            if (entry.Stamp != 0 && entry.BoltedTo == grid && entry.Coordinates.Position == xform.LocalPosition
                && entry.Rotation == xform.LocalRotation && entry.Config == entry.Blip.Config && entry.GridConfig == entry.Blip.GridConfig)
                return;

            entry.BoltedTo = grid;
            entry.Coordinates = GetNetCoordinates(xform.Coordinates);
            entry.Velocity = Vector2.Zero;
            entry.Rotation = xform.LocalRotation;
            entry.Config = entry.Blip.Config;
            entry.GridConfig = entry.Blip.GridConfig;
            entry.Stamp = WGNextStamp();
            return;
        }

        entry.Stamp = 0;
        var velocity = _physics.GetMapLinearVelocity(entry.Uid, entry.Physics, xform);

        // Parented to neither the map nor a grid, it might not be in a client's view.
        var coords = xform.Coordinates;
        if (xform.ParentUid != xform.MapUid && xform.ParentUid != grid)
            coords = _xform.WithEntityId(coords, grid ?? xform.MapUid!.Value);

        var rotation = _xform.GetWorldRotation(xform);
        if (grid is { } gridUid)
        {
            var gridXform = Transform(gridUid);
            if (TryComp<PhysicsComponent>(gridUid, out var gridBody))
                velocity -= _physics.GetLinearVelocity(gridUid, coords.Position, gridBody);

            velocity = (-gridXform.LocalRotation).RotateVec(velocity);
            rotation -= gridXform.LocalRotation;
        }

        entry.Coordinates = GetNetCoordinates(coords);
        entry.Velocity = velocity;
        entry.Rotation = rotation;
    }

    /// <summary>A config's place in the palette. Neighbouring blips mostly share one, which is cheaper to compare than to hash.</summary>
    private ushort WGConfigIndex(BlipConfig config, ref (BlipConfig Config, ushort Index)? last)
    {
        if (last is { } known && known.Config == config)
            return known.Index;

        var index = GetOrAddConfig(config);
        last = (config, index);
        return index;
    }
}
