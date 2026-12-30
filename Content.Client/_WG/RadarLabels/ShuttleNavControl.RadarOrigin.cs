using System.Numerics;

namespace Content.Client.Shuttles.UI;

// Distances and bearings are the ship's own, also while the view is dragged away from it.
public partial class ShuttleNavControl
{
    /// <summary>Where the ship's radar is on its map. The view's own coordinates stay behind once it is dragged.</summary>
    private Vector2 WgOwnPosition => _transform.ToMapCoordinates(
        _wgRadarOrigin is { } origin && origin.IsValid(EntManager) ? origin : _coordinates!.Value).Position;

    protected override Vector2 WgInstrumentCentre
    {
        get
        {
            if (_coordinates is not { } coordinates || _rotation is not { } rotation)
                return MidPointVector;

            var centre = _transform.ToMapCoordinates(coordinates).Offset(rotation.RotateVec(Offset)).Position;
            var away = (-rotation).RotateVec(WgOwnPosition - centre);
            return ScalePosition(new Vector2(away.X, -away.Y));
        }
    }
}
