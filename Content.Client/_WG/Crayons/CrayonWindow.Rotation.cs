using Content.Client._WG.Crayons;
using Robust.Client.Graphics;

namespace Content.Client.Crayon.UI;

public sealed partial class CrayonWindow
{
    /// <summary>Puts the rotation slider under the search box.</summary>
    public void WgAddRotationBar(WGCrayonRotationBar bar)
    {
        bar.Drawing = () => (WgSelectedTexture(), _color);
        Search.Parent!.AddChild(bar);
        bar.SetPositionInParent(Search.GetPositionInParent() + 1);
    }

    private Texture? WgSelectedTexture()
    {
        if (_decals == null)
            return null;

        foreach (var drawings in _decals.Values)
        {
            foreach (var (name, texture) in drawings)
            {
                if (name == _selected)
                    return texture;
            }
        }

        return null;
    }
}
