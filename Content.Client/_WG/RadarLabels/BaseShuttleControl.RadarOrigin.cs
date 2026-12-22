using System.Numerics;

namespace Content.Client.Shuttles.UI;

public partial class BaseShuttleControl
{
    /// <summary>What the range rings, the bearings and the north line are drawn round, in pixels: the middle of the view.</summary>
    protected virtual Vector2 WgInstrumentCentre => MidPointVector;

    /// <summary>How far that is from the middle of the view, which the rings and lines have to reach beyond it.</summary>
    protected float WgInstrumentShift => (WgInstrumentCentre - MidPointVector).Length();

    /// <summary>The same in metres.</summary>
    protected float WgInstrumentShiftMetres => MinimapScale > 0f ? WgInstrumentShift / MinimapScale : 0f;
}
