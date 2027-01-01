using System.Numerics;
using Content.Client._WG.PlanetScan;
using Content.Shared._FarHorizons.StarSystem.Helpers;
using Content.Shared._WG.Planets;
using Content.Shared.Shuttles.UI.MapObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client.Shuttles.UI;

public sealed partial class ShuttleMapControl
{
    /// <summary>The smallest radius a world is drawn at on the shuttle map, in virtual pixels.</summary>
    private const float WgScopeMinRadius = 10f;

    private WGPlanetScopeSprites? _wgScopeSprites;
    private WGPlanetScanner _wgPlanetScanner = default!;

    /// <summary>Lays the planet scan over the shuttle map.</summary>
    private void WgAddPlanetScanner()
    {
        _wgPlanetScanner = new WGPlanetScanner(this,
            () => ViewingMap == MapId.Nullspace || InFtl ? null : (WgWorldToView(), ViewingMap),
            WgScopeMinRadius, () => _console)
        {
            Name = "PlanetScan",
        };
        AddChild(_wgPlanetScanner);
        LayoutContainer.SetAnchorPreset(_wgPlanetScanner, LayoutContainer.LayoutPreset.Wide);
    }

    /// <summary>Opens a world's scan when it is picked from the destination list, and closes it when something else is.</summary>
    public void WgPickMapObject(IMapObject mapObject)
    {
        var body = mapObject is ShuttleBeaconObject beacon && EntManager.TryGetEntity(beacon.Entity, out var uid) &&
            EntManager.HasComponent<WGSectorPlanetComponent>(uid) ? uid : null;
        _wgPlanetScanner.Pick(body);
    }

    /// <summary>World to this control's pixels, as <see cref="ScalePosition"/> places things.</summary>
    private Matrix3x2 WgWorldToView()
    {
        return Matrix3Helpers.CreateInverseTransform(Offset, Angle.Zero)
               * Matrix3x2.CreateScale(new Vector2(MinimapScale, -MinimapScale))
               * Matrix3x2.CreateTranslation(MidPointVector);
    }

    /// <summary>Draws the star system's worlds as themselves, at a size that reads as a world; false leaves them to upstream.</summary>
    private bool WgDrawScopePlanets(DrawingHandleScreen handle, PlanetarySystem system, EntityUid? mapUid)
    {
        if (!EntManager.TryGetComponent<TransformComponent>(mapUid, out var xform))
            return false;

        _wgScopeSprites ??= new WGPlanetScopeSprites(EntManager, IoCManager.Resolve<IPrototypeManager>());
        _wgScopeSprites.Draw(handle, xform.MapID, system, WgWorldToView(), WgScopeMinRadius * UIScale,
            new UIBox2(Vector2.Zero, PixelSize));
        return true;
    }
}
