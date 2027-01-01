using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics;
using Robust.Shared.Graphics.RSI;

namespace Content.Client._WG.CustomMarkings;

// Some layers of a body are not drawn themselves but hand their frame to the shader of another, as the map that
// reshapes a marking on digitigrade legs does. The sprite system does that as it draws a sprite; the canvas draws a
// body's layers one by one, and learns here what each one's shader needs.
public sealed partial class CustomMarkingSystem
{
    /// <summary>Lists what a sprite's undrawn layers hand to the shaders of others in a facing. Erase masks are left out, as the canvas has its own.</summary>
    public void GetShaderFeeds(Entity<SpriteComponent?> sprite, int facing, List<CustomMarkingShaderFeed> feeds)
    {
        feeds.Clear();
        if (sprite.Comp is not { } comp)
            return;

        foreach (var spriteLayer in comp.AllLayers)
        {
            if (spriteLayer is not SpriteComponent.Layer { Visible: true, Blank: false, CopyToShaderParameters: { } copy } layer
                || copy.ParameterTexture is not { } parameter
                || parameter == EraseMaskParameter
                || !TryGetLayer(sprite, copy.LayerKey, out var target)
                || comp[target] is not SpriteComponent.Layer { Shader: { Disposed: false } shader }
                || FrameOf(layer, facing) is not { } frame)
                continue;

            // Where the frame lies in its sheet: first the bottom left corner, then the top right. Rows count from the bottom.
            var sheet = frame;
            var region = new UIBox2(0, 0, frame.Width, frame.Height);
            if (frame is AtlasTexture atlas)
            {
                sheet = atlas.SourceTexture;
                region = atlas.SubRegion;
            }

            var (width, height) = sheet.Size;
            var uv = new Vector4(region.Left / width, (height - region.Bottom) / height, region.Right / width, (height - region.Top) / height);
            feeds.Add(new CustomMarkingShaderFeed(target, shader, parameter, sheet, copy.ParameterUV, uv));
        }
    }

    /// <summary>The first frame of a layer in a facing, or null if it has none.</summary>
    public static Texture? FrameOf(SpriteComponent.Layer layer, int facing)
    {
        return layer.ActualRsi is { } rsi && rsi.TryGetState(layer.State, out var state)
            ? state.GetFrame(state.RsiDirections == RsiDirectionType.Dir1 ? RsiDirection.South : (RsiDirection) facing, 0)
            : layer.Texture;
    }
}

/// <summary>A texture one layer of a sprite hands to the shader of another.</summary>
/// <param name="Layer">The index of the layer drawn with the shader.</param>
/// <param name="Shader">That layer's shader.</param>
/// <param name="Parameter">The shader parameter that takes the texture.</param>
/// <param name="Sheet">The whole texture the frame is in.</param>
/// <param name="UVParameter">The shader parameter that takes the frame's place in the sheet, if any.</param>
/// <param name="UV">The frame's left, bottom, right and top in the sheet, from 0 to 1.</param>
public readonly record struct CustomMarkingShaderFeed(
    int Layer,
    ShaderInstance Shader,
    string Parameter,
    Texture Sheet,
    string? UVParameter,
    Vector4 UV);
