using System.Linq;
using Content.Client._WG.LoreBook;
using Content.Client._WG.PdaUi;
using Content.Client.Paper.UI;
using Content.Client.ParticleAccelerator.UI;
using Content.Client.PDA.Ringer;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Maths;

namespace Content.Client._WG.UserInterface.ResizeEdges;

/// <summary>
/// Gives every resizable window a <see cref="WGResizeEdge"/> on all four sides, so its resize grab works over its
/// contents and just past its frame instead of only on the few pixels of bare frame. No window has to opt in.
/// </summary>
public sealed class WGResizeEdgesUIController : UIController
{
    public override void Initialize()
    {
        base.Initialize();
        UIManager.WindowRoot.OnChildAdded += OnWindowAdded;
    }

    private static void OnWindowAdded(Control child)
    {
        if (child is not BaseWindow window || !ResizesFromEdges(window) || window.Children.OfType<WGResizeEdge>().Any())
            return;

        window.AddChild(new WGResizeEdge(DirectionFlag.North | DirectionFlag.South | DirectionFlag.East | DirectionFlag.West,
            () => window.Resizable));
    }

    /// <summary>
    /// Windows whose drag mode resizes from a margin. A bare <see cref="BaseWindow"/> never resizes, and the excluded
    /// ones only ever move without turning <see cref="BaseWindow.Resizable"/> off.
    /// </summary>
    private static bool ResizesFromEdges(BaseWindow window)
    {
        return window is (FancyWindow or DefaultWindow or PaperWindow or WGLoreBookWindow or PdaOsWindow)
            and not (RingtoneMenu or ParticleAcceleratorControlMenu);
    }
}
