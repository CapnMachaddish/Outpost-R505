using Content.Client._WG.BodyRig;
using Content.Client._WG.CustomMarkings;
using Content.Shared._WG.BodyRig;
using Robust.Client.Graphics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client._WG.CharacterStudio;

/// <summary>
/// A custom body in one facing as the canvas needs it: at each depth, what draws under the part being edited and
/// what draws over it, as small textures, so the part can be drawn between them as it changes.
/// </summary>
public sealed class StudioStack : IDisposable
{
    public const int Depths = 3;

    /// <summary>How strongly the other parts are drawn while the edited one is isolated, or the other items while faded.</summary>
    internal const float IsolatedAlpha = 0.25f;

    private readonly IClyde _clyde = IoCManager.Resolve<IClyde>();
    private readonly OwnedTexture?[] _under = new OwnedTexture?[Depths];
    private readonly OwnedTexture?[] _over = new OwnedTexture?[Depths];

    private BodyRigData? _source;
    private BodyRigData? _tinted;
    private Color _skin;
    private Color _eyes;

    /// <summary>The depth the edited part draws at.</summary>
    public int Depth { get; private set; }

    /// <summary>Whether the other parts are drawn faint, to work on the edited one alone.</summary>
    public bool Isolated { get; set; }

    /// <param name="picked">The part being edited, left out; -1 for none.</param>
    /// <param name="hidden">Parts not drawn.</param>
    public void Update(BodyRigData body, int facing, int picked, HashSet<int> hidden, Color skin, Color eyes)
    {
        Clear();
        if (_tinted == null || !ReferenceEquals(_source, body) || _skin != skin || _eyes != eyes)
        {
            _source = body;
            _skin = skin;
            _eyes = eyes;
            _tinted = BodyRigRules.Tint(body, skin, eyes);
        }

        var under = new List<int>[Depths];
        var over = new List<int>[Depths];
        for (var d = 0; d < Depths; d++)
        {
            under[d] = new List<int>();
            over[d] = new List<int>();
        }

        Depth = picked < 0 ? Depths - 1 : (int) body.Parts[picked].Depth[facing];
        var passed = false;
        foreach (var index in CustomMarkingSystem.RigOrder(body, facing))
        {
            if (index == picked)
            {
                passed = true;
                continue;
            }

            // At the edited part's own depth the split is by draw order; every other depth is wholly on one side.
            var depth = (int) body.Parts[index].Depth[facing];
            if (!hidden.Contains(index))
                (passed && depth == Depth ? over : under)[depth].Add(index);
        }

        for (var d = 0; d < Depths; d++)
        {
            _under[d] = Load(_tinted, under[d], facing);
            _over[d] = Load(_tinted, over[d], facing);
        }
    }

    /// <summary>Some parts of a body in one facing as a texture, for the caller to dispose of; null for none.</summary>
    public OwnedTexture? Load(BodyRigData body, List<int> parts, int facing)
    {
        if (parts.Count == 0)
            return null;

        var canvas = body.Canvas;
        var sheet = new byte[BodyRigRules.SheetBytes(canvas)];
        BodyRigBaker.Composite(body, parts, facing, sheet);
        using var image = new Image<Rgba32>(canvas, canvas);
        StudioThumbnail.Draw(sheet, canvas, facing, new UIBox2i(0, 0, canvas, canvas), image);
        return _clyde.LoadTextureFromImage(image, "wg-character-studio");
    }

    /// <summary>Draws what is at one depth, with the edited part between its halves where that is its depth.</summary>
    public void DrawDepth(DrawingHandleScreen handle, int depth, UIBox2 box, Action part)
    {
        var faint = Isolated ? Color.White.WithAlpha(IsolatedAlpha) : Color.White;
        if (_under[depth] is { } under)
            handle.DrawTextureRect(under, box, faint);

        if (depth == Depth)
            part();

        if (_over[depth] is { } over)
            handle.DrawTextureRect(over, box, faint);
    }

    /// <summary>The sprite layer that draws a depth on a humanoid.</summary>
    public static string LayerKey(int depth)
    {
        return depth switch
        {
            (int) BodyRigDepth.Behind => BodyRigSystem.BehindKey,
            (int) BodyRigDepth.Body => BodyRigSystem.BodyKey,
            _ => BodyRigSystem.FrontKey,
        };
    }

    private void Clear()
    {
        for (var d = 0; d < Depths; d++)
        {
            _under[d]?.Dispose();
            _over[d]?.Dispose();
            _under[d] = null;
            _over[d] = null;
        }
    }

    public void Dispose()
    {
        Clear();
    }
}
