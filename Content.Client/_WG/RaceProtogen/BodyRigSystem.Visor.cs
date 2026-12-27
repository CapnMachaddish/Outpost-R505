using System.Numerics;
using Content.Client._WG.RaceProtogen;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Utility;

namespace Content.Client._WG.BodyRig;

/// <summary>Raised on a wearer whose custom body has a visor when that lies elsewhere or its body is turned.</summary>
[ByRefEvent]
public readonly record struct BodyRigVisorMovedEvent;

/// <summary>How the visor of a worn body is drawn now.</summary>
/// <param name="Cut">Its outline in the frame the body is in, or null while none of it shows.</param>
/// <param name="Offset">Where the middle of that is from the sprite's, in metres.</param>
/// <param name="Depth">What it is drawn at in the facing shown.</param>
public readonly record struct BodyRigVisorPlace(BodyRigVariant Variant, int Part, WGVisorCut? Cut, Vector2 Offset, BodyRigDepth Depth);

// The visor of a custom body. The part is drawn with the body like any other, and the face goes over it on layers of its
// own (WGProtogenVisorSystem), cut to what shows of the part in each frame.
public sealed partial class BodyRigSystem
{
    /// <summary>Where the visor of the body a humanoid wears is now. False for a body without one, or no custom body.</summary>
    /// <param name="overEyes">Whether it lies over parts in the color of the eyes.</param>
    public bool TryGetVisor(EntityUid uid, bool overEyes, out BodyRigVisorPlace place)
    {
        place = default;
        if (!_worn.TryGetValue(uid, out var worn) || WGVisorParts.Find(worn.Variant.Rig) is not (>= 0 and var part))
            return false;

        // A part that loops shows the step of its loop, unless the frame the body is in changes it.
        var looped = worn.Variant.Baked.Looped.FindIndex(loop => loop.Parts[part]);
        var step = looped < 0 ? new BodyRigStep(worn.Posed, 0, Vector2.Zero) : StepOf(worn, looped);
        var frame = step.Posed?.Frame ?? (step.Step > 0 ? worn.Variant.Baked.Looped[looped].Frames[step.Step - 1] : null);

        var variant = worn.Variant;
        if (!variant.Visors.TryGetValue((frame, overEyes), out var cut))
        {
            cut = WGVisorCut.Of(variant.Rig, BodyRigRules.Showing(variant.Rig, variant.Present), frame, overEyes);
            variant.Visors[(frame, overEyes)] = cut;
            // Counted with the rest of the body, which goes once there is too much of all of them.
            if (cut != null && !variant.Evicted)
            {
                variant.Bytes += cut.Bytes;
                _variantBytes += cut.Bytes;
            }
        }

        var offset = Vector2.Zero;
        if (cut != null)
        {
            var middle = (Vector2) cut.Corner + new Vector2(cut.Span, cut.Span) / 2f - new Vector2(variant.Canvas, variant.Canvas) / 2f;
            offset = new Vector2(middle.X, -middle.Y) / EyeManager.PixelsPerMeter
                     + BodyOffset(variant.Rig) + ToOffset(cut.Moves[worn.Facing]) + step.Move;
        }

        place = new BodyRigVisorPlace(variant, part, cut, offset, variant.Rig.Parts[part].Depth[worn.Facing]);
        return true;
    }

    /// <summary>The layer at the top of a depth of a body, for what lies right on it.</summary>
    public bool TryGetTop(Entity<SpriteComponent?> sprite, BodyRigDepth depth, out int index)
    {
        return TryGetTop(sprite, depth switch
        {
            BodyRigDepth.Behind => BehindKey,
            BodyRigDepth.Body => BodyKey,
            _ => FrontKey,
        }, out index);
    }

    private void PlaceVisor(EntityUid uid, Worn worn)
    {
        if (WGVisorParts.Find(worn.Variant.Rig) < 0)
            return;

        var moved = new BodyRigVisorMovedEvent();
        RaiseLocalEvent(uid, ref moved);
    }

    /// <summary>
    /// Takes the visor out of a doll's looks as a part of its own, marked as the visor: its visor marking, or the one its
    /// player made. Null for a doll without either.
    /// </summary>
    private (BodyRigPart Part, int Index)? TakeVisor(
        Entity<SpriteComponent> doll,
        HumanoidAppearanceComponent humanoid,
        List<Look> looks,
        Dictionary<(ResPath, string), StateArt> art,
        byte[][] limbs)
    {
        if (!TryComp<WGProtogenVisorComponent>(doll, out var visor))
            return null;

        var worn = looks.FindAll(look => IsVisor(visor, look.Marking));
        if (worn.Count > 0)
        {
            looks.RemoveAll(worn.Contains);
            if (MakePart(worn, art, limbs) is not { } marked)
                return null;

            marked.Visor = true;
            marked.Parent = Head;
            return (marked, worn[0].Index);
        }

        // Either layer of it can have nothing to show.
        if (!_sprite.LayerMapTryGet(doll.AsNullable(), WGProtogenVisorSystem.LitLayer, out var layer, false)
            || !_sprite.LayerMapTryGet(doll.AsNullable(), WGProtogenVisorSystem.GlowLayer, out var glow, false)
            || !doll.Comp[layer].Visible && !doll.Comp[glow].Visible
            || WGVisorHeads.Find(visor, humanoid) is not { } id || !_proto.TryIndex(id, out var head)
            || DesignSheet(humanoid.Visor, head) is not { } sheet)
            return null;

        var part = new BodyRigPart
        {
            Name = BodyRigRules.CleanName(Loc.GetString("wg-visor-part", WGVisorHeads.Name(visor.Kind))),
            Pixels = sheet,
            Parent = Head,
            Visor = true,
        };
        part.WearAll(BodyRigWear.Under);
        return (part, layer);
    }

    /// <summary>
    /// Marks what a species marking was made into as a visor, if it is one. Under a visor of the player's making the marking
    /// isn't drawn, and that one is taken for it.
    /// </summary>
    private void AddVisor(
        Entity<SpriteComponent> doll,
        HumanoidAppearanceComponent humanoid,
        string marking,
        BodyRigData loose,
        List<Look> looks,
        Dictionary<(ResPath, string), StateArt> art,
        byte[][] limbs)
    {
        if (!TryComp<WGProtogenVisorComponent>(doll, out var visor) || !IsVisor(visor, marking))
            return;

        if (loose.Parts.Count == 0 && TakeVisor(doll, humanoid, looks, art, limbs) is { } own)
        {
            own.Part.Parent = -1;
            loose.Parts.Add(own.Part);
        }

        if (loose.Parts.Count > 0)
            loose.Parts[0].Visor = true;
    }

    private static bool IsVisor(WGProtogenVisorComponent visor, string? marking)
    {
        return marking != null && WGVisorHeads.Replaces(visor, marking);
    }

    /// <summary>
    /// The screen a design makes on the head of a species as art of a part, on the large canvas. A pixel of the body is drawn
    /// where at least half of it is screen.
    /// </summary>
    private byte[]? DesignSheet(string code, WGVisorHeadPrototype head)
    {
        if (WGVisorCode.Read(code, _proto) is not { } design || !_proto.TryIndex<WGVisorOutlinePrototype>(design.Outline, out var outline))
            return null;

        const int size = WGVisorScreen.HeadSize / 2, left = LookMargin + 8;
        var fine = WGVisorRaster.DrawBlank(design, WGVisorScreen.OnHead(design, head, outline), _proto);
        var sheet = new byte[BodyRigRules.SheetBytes(BodyRigRules.MaxCanvas)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    int red = 0, green = 0, blue = 0, count = 0;
                    for (var i = 0; i < 4; i++)
                    {
                        var from = BodyRigRules.PixelIndex(WGVisorScreen.HeadSize, f, x * 2 + i % 2, y * 2 + i / 2);
                        if (fine[from + 3] == 0)
                            continue;

                        red += fine[from];
                        green += fine[from + 1];
                        blue += fine[from + 2];
                        count++;
                    }

                    if (count < 2)
                        continue;

                    var to = BodyRigRules.PixelIndex(BodyRigRules.MaxCanvas, f, left + x, LookMargin + y);
                    sheet[to] = (byte) (red / count);
                    sheet[to + 1] = (byte) (green / count);
                    sheet[to + 2] = (byte) (blue / count);
                    sheet[to + 3] = byte.MaxValue;
                }
            }
        }

        return sheet;
    }
}
