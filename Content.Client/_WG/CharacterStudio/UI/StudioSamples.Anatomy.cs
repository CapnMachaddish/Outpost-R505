using System.Numerics;
using Content.Client._WG.Genitals;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Prototypes;
using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;

namespace Content.Client._WG.CharacterStudio.UI;

// Anatomy is shown as the character has it, and only to whoever is shown anatomy at all.
public sealed partial class StudioSamples
{
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();

    /// <summary>Whether a doll has the organ an anchor places and the player is shown it.</summary>
    public bool Has(EntityUid? doll, BodyRigAnchorSlot slot)
    {
        return ShapesOf(doll, slot).Count > 0;
    }

    /// <summary>A doll's organ seen from one side, its sprites from the bottom up, and where the middle of its art is in the human frame.</summary>
    public (List<(Texture Texture, Color Color)> Textures, Vector2 Middle) Get(BodyRigAnchorSlot slot, EntityUid? doll, int facing)
    {
        var textures = new List<(Texture, Color)>();
        Vector2? middle = null;
        foreach (var (organ, shape) in ShapesOf(doll, slot))
        {
            var path = GenitalSpriteResolver.RsiPath(shape.Sprite);
            if (!GenitalSpriteResolver.TryGetState(shape, organ.Step, false, false, out var name)
                || Find(path, name) is not var (rsi, state))
            {
                continue;
            }

            textures.Add((state.GetFrame((RsiDirection) facing, 0), organ.Color));
            // Seen from behind there is nothing, and it is dragged by where it is from the front.
            middle = Middle(rsi, state, facing) ?? Middle(rsi, state, (int) RsiDirection.South) ?? middle;
        }

        return (textures, middle ?? new Vector2(BodyRigRules.FrameSize, BodyRigRules.FrameSize) / 2);
    }

    private List<(GenitalOrganState Organ, GenitalShapePrototype Shape)> ShapesOf(EntityUid? doll, BodyRigAnchorSlot slot)
    {
        var shapes = new List<(GenitalOrganState, GenitalShapePrototype)>();
        if (!_entities.TryGetComponent(doll, out GenitalsComponent? genitals)
            || !_entities.System<ClientGenitalConsentSystem>().CanViewerSee(doll.Value))
        {
            return shapes;
        }

        foreach (var organ in new[] { GenitalSlot.Testicles, GenitalSlot.Penis, GenitalSlot.Vagina, GenitalSlot.Breasts })
        {
            if (GenitalsVisualizerSystem.AnchorOf(organ) != slot || !genitals.HasExternalOrgan(organ))
                continue;

            var state = organ switch
            {
                GenitalSlot.Testicles => genitals.Testicles,
                GenitalSlot.Penis => genitals.Penis,
                GenitalSlot.Vagina => genitals.Vagina,
                _ => genitals.Breasts,
            };
            if (state is { Shape: { } id } known && _proto.TryIndex(id, out var shape))
                shapes.Add((known, shape));
        }

        return shapes;
    }
}
