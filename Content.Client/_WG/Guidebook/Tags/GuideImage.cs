using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using Content.Client.Guidebook.Richtext;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook.Tags;

/// <summary>
/// <c>&lt;GuideImage Path="/Textures/..." State="..." Scale="2" Caption="..."/&gt;</c>: a centred picture with a caption
/// under it. <c>Path</c> is a texture, or an RSI with <c>State</c>. A missing picture leaves the caption and a warning.
/// </summary>
[UsedImplicitly]
public sealed class GuideImage : BoxContainer, IDocumentTag
{
    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        HorizontalAlignment = HAlignment.Center;
        Margin = new Thickness(4, 8);

        args.TryGetValue("Path", out var path);
        args.TryGetValue("State", out var state);
        var scale = args.TryGetValue("Scale", out var scaleText)
                    && float.TryParse(scaleText, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                    && parsed > 0
            ? parsed
            : 1f;

        if (TryLoad(path, state, out var texture))
        {
            AddChild(new TextureRect
            {
                Texture = texture,
                TextureScale = new Vector2(scale, scale),
                Stretch = TextureRect.StretchMode.KeepCentered,
                HorizontalAlignment = HAlignment.Center,
            });
        }
        else
        {
            var what = state == null ? path : string.Concat(path, " state ", state);
            Logger.GetSawmill("guidebook").Warning($"GuideImage couldn't load {what}.");
        }

        args.TryGetValue("Caption", out var caption);
        if (string.IsNullOrWhiteSpace(caption) && texture == null)
            caption = Loc.GetString("wg-guidebook-image-missing");

        if (!string.IsNullOrWhiteSpace(caption))
        {
            AddChild(new Label
            {
                Text = caption,
                HorizontalAlignment = HAlignment.Center,
                FontColorOverride = Color.LightGray,
            });
        }

        control = this;
        return true;
    }

    private static bool TryLoad(string? path, string? state, [NotNullWhen(true)] out Texture? texture)
    {
        texture = null;
        if (string.IsNullOrWhiteSpace(path) || !path.StartsWith('/'))
            return false;

        try
        {
            var cache = IoCManager.Resolve<IResourceCache>();
            var resPath = new ResPath(path);
            if (string.IsNullOrEmpty(state))
            {
                if (!cache.TryGetResource<TextureResource>(resPath, out var single))
                    return false;

                texture = single.Texture;
                return true;
            }

            if (!cache.TryGetResource<RSIResource>(resPath, out var rsi) || !rsi.RSI.TryGetState(state, out var rsiState))
                return false;

            texture = rsiState.Frame0;
            return true;
        }
        catch (Exception e)
        {
            Logger.GetSawmill("guidebook").Warning($"GuideImage {path}: {e.Message}");
            texture = null;
            return false;
        }
    }
}
