using Content.Client._WG.Crayons;
using Content.Shared._WG.Crayons;

namespace Content.Client.Crayon.UI;

public sealed partial class CrayonBoundUserInterface
{
    private void WgAddRotation(CrayonWindow window)
    {
        var bar = new WGCrayonRotationBar();
        if (EntMan.TryGetComponent(Owner, out WGCrayonRotationComponent? turned))
            bar.SetRotation(turned.Rotation);

        bar.OnRotated += rotation => SendMessage(new WGCrayonRotateMessage(rotation));
        window.WgAddRotationBar(bar);
    }
}
