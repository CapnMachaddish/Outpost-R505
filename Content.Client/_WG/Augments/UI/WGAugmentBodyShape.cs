using System.Numerics;
using Content.Client._WG.CustomMarkings;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BodyRig;

namespace Content.Client._WG.Augments.UI;

/// <summary>
/// A custom body as the creator's doll shows it from the front: the outline of each limb, and which limb is on top at
/// each pixel. What is drawn on a limb without being one counts as that limb.
/// </summary>
public sealed class WGAugmentBodyShape
{
    public readonly BodyRigData Rig;

    /// <summary>The part at each place.</summary>
    public readonly Dictionary<WGAugmentPlace, int> Parts;

    /// <summary>The silhouette of each place's part, in canvas pixels.</summary>
    public readonly Dictionary<WGAugmentPlace, WGAugmentMask> Masks = new();

    /// <summary>Where the canvas sits from the sprite's centre, in sprite pixels.</summary>
    public readonly Vector2 Origin;

    /// <summary>How far the drawn body reaches from the sprite's centre, in sprite pixels.</summary>
    public readonly float Reach = BodyRigRules.FrameSize / 2f;

    private readonly WGAugmentPlace?[] _top;

    public WGAugmentBodyShape(BodyRigData rig)
    {
        Rig = rig;
        Parts = WGAugmentLayout.Parts(rig);
        Origin = -new Vector2(rig.FrameX + BodyRigRules.FrameSize / 2, rig.FrameY + BodyRigRules.FrameSize / 2);
        _top = new WGAugmentPlace?[rig.Canvas * rig.Canvas];

        var places = new Dictionary<int, WGAugmentPlace>();
        foreach (var (place, part) in Parts)
        {
            places[part] = place;
        }

        var opaque = new Dictionary<WGAugmentPlace, bool[]>();
        foreach (var part in CustomMarkingSystem.RigOrder(rig, 0))
        {
            var bearer = rig.Parts[part].Kind == BodyRigKind.None ? BodyRigRules.Bearer(rig, part) : part;
            if (!places.TryGetValue(bearer, out var place))
                place = WGAugmentSlot.Chest;
            if (!opaque.TryGetValue(place, out var mask))
                opaque[place] = mask = new bool[_top.Length];

            for (var i = 0; i < _top.Length; i++)
            {
                if (rig.Parts[part].Pixels[BodyRigRules.PixelIndex(rig.Canvas, 0, i % rig.Canvas, i / rig.Canvas) + 3] == 0)
                    continue;

                mask[i] = true;
                _top[i] = place;
            }
        }

        foreach (var (place, pixels) in opaque)
        {
            var mask = WGAugmentMask.From(rig.Canvas, rig.Canvas, pixels);
            Masks[place] = mask;
            if (mask.Pixels.Count == 0)
                continue;

            var min = mask.Bounds.TopLeft + Origin;
            var max = mask.Bounds.BottomRight + Origin;
            Reach = MathF.Max(Reach, MathF.Max(MathF.Max(-min.X, -min.Y), MathF.Max(max.X, max.Y)));
        }
    }

    /// <summary>The limb on top at a canvas pixel.</summary>
    public WGAugmentPlace? At(int x, int y)
    {
        return x >= 0 && y >= 0 && x < Rig.Canvas && y < Rig.Canvas ? _top[y * Rig.Canvas + x] : null;
    }
}
