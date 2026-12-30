using System.Linq;
using Content.Client.DisplacementMap;
using Content.Shared._WG.LegStyle;
using Content.Shared.DisplacementMap;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.Client._WG.LegStyle;

/// <summary>
/// Fits clothing and leg markings to a character's picked legs.
/// </summary>
public sealed partial class LegStyleSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private DisplacementMapSystem _displacement = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IResourceCache _resources = default!;

    /// <summary>The shader that reshapes a leg marking and cuts it to its own leg.</summary>
    public const string MarkingShader = "WGLegMarkingDisplaced";

    /// <summary>
    /// The sprite a leg or foot marking draws on the picked legs: the same state from the style's redrawn art when it
    /// has one, else the marking's own.
    /// </summary>
    public SpriteSpecifier.Rsi SwapMarking(HumanoidAppearanceComponent humanoid, HumanoidVisualLayers part, SpriteSpecifier.Rsi rsi)
    {
        if (part is not (HumanoidVisualLayers.LLeg or HumanoidVisualLayers.RLeg or HumanoidVisualLayers.LFoot or HumanoidVisualLayers.RFoot)
            || humanoid.LegStyle is not { } id
            || !_proto.TryIndex(id, out var style))
        {
            return rsi;
        }

        var path = Rooted(rsi.RsiPath);
        foreach (var (from, to) in style.MarkingSwaps)
        {
            if (path != Rooted(new ResPath(from)))
                continue;

            return _resources.TryGetResource<RSIResource>(Rooted(new ResPath(to)), out var redrawn)
                && redrawn.RSI.TryGetState(rsi.RsiState, out _)
                ? new SpriteSpecifier.Rsi(new ResPath(to), rsi.RsiState)
                : rsi;
        }

        return rsi;
    }

    /// <summary>A sprite path under /Textures; marking sprites keep the path as written, which may leave out the root.</summary>
    private static ResPath Rooted(ResPath rsi)
    {
        return rsi.IsRooted ? rsi : SpriteSpecifierSerializer.TextureRoot / rsi;
    }

    /// <summary>
    /// The displacement map a clothing slot uses on this wearer, given the one its species would use.
    /// </summary>
    public DisplacementData? GetDisplacement(EntityUid wearer, string slot, DisplacementData? species)
    {
        if (!TryComp<HumanoidAppearanceComponent>(wearer, out var humanoid)
            || humanoid.LegStyle is not { } id
            || !_proto.TryIndex(id, out var style)
            || !style.DisplacementSlots.Contains(slot))
        {
            return species;
        }

        if (humanoid.Sex == Sex.Female && style.FemaleDisplacements.TryGetValue(slot, out var female))
            return female;

        return style.Displacements.GetValueOrDefault(slot);
    }

    /// <summary>
    /// The layer a marking goes above. A leg or foot marking takes the upper base of its pair, or the other limb's
    /// bare skin hides it whenever its own limb is the near one in a side view.
    /// </summary>
    public int MarkingAnchor(Entity<SpriteComponent> sprite, HumanoidVisualLayers part, int layer)
    {
        HumanoidVisualLayers? pair = part switch
        {
            HumanoidVisualLayers.LLeg => HumanoidVisualLayers.RLeg,
            HumanoidVisualLayers.RLeg => HumanoidVisualLayers.LLeg,
            HumanoidVisualLayers.LFoot => HumanoidVisualLayers.RFoot,
            HumanoidVisualLayers.RFoot => HumanoidVisualLayers.LFoot,
            _ => null,
        };

        return pair is { } other && _sprite.LayerMapTryGet((sprite.Owner, sprite.Comp), other, out var index, false)
            ? Math.Max(layer, index)
            : layer;
    }

    /// <summary>
    /// Reshapes a newly added leg or foot marking layer on digitigrade legs with the map its clothing uses, as most
    /// markings are drawn for plantigrade legs. Art the style lists as drawn for its legs is left alone.
    /// </summary>
    public void FitMarking(Entity<HumanoidAppearanceComponent, SpriteComponent> ent, HumanoidVisualLayers part, string layerId, ResPath rsi, ProtoId<MarkingPrototype> marking)
    {
        var slot = part switch
        {
            HumanoidVisualLayers.LLeg or HumanoidVisualLayers.RLeg => "jumpsuit",
            HumanoidVisualLayers.LFoot or HumanoidVisualLayers.RFoot => "shoes",
            _ => null,
        };

        var path = Rooted(rsi);
        if (slot is not { } fitSlot
            || ent.Comp1.LegStyle is not { } id
            || !_proto.TryIndex(id, out var style)
            || style.Stance != LegStance.Digitigrade
            || style.FittedMarkings.Any(folder => path.TryRelativeTo(SpriteSpecifierSerializer.TextureRoot / folder, out _))
            || style.MarkingSwaps.Values.Any(redrawn => path == Rooted(new ResPath(redrawn)))
            || GetDisplacement(ent, fitSlot, null) is not { } data
            || !_sprite.LayerMapTryGet((ent.Owner, ent.Comp2), layerId, out var index, false))
        {
            return;
        }

        // A clothing map pulls both legs of a side view from where the one plantigrade leg stood, so the marking is
        // cut to its own leg and foot. Without both outlines it is only reshaped, as is art drawn for both legs at once.
        var paired = style.PairedMarkings.Contains(marking);
        var (leg, foot) = part is HumanoidVisualLayers.LLeg or HumanoidVisualLayers.LFoot
            ? (HumanoidVisualLayers.LLeg, HumanoidVisualLayers.LFoot)
            : (HumanoidVisualLayers.RLeg, HumanoidVisualLayers.RFoot);
        var legMask = paired ? null : Outline((ent.Owner, ent.Comp2), leg, layerId, "legMask");
        var footMask = paired ? null : Outline((ent.Owner, ent.Comp2), foot, layerId, "footMask");
        if (legMask != null && footMask != null)
            data = new DisplacementData { SizeMaps = data.SizeMaps, ShaderOverride = MarkingShader };

        if (!_displacement.TryAddDisplacement(data, ent.Comp2, index, layerId, new HashSet<string>()))
            return;

        ent.Comp1.ClientMarkingLayers.Add($"{layerId}-displacement");
        if (legMask == null || footMask == null)
            return;

        // Shader-parameter layers sit below the layer they feed.
        foreach (var (mask, key) in new[] { (legMask, $"{layerId}-legmask"), (footMask, $"{layerId}-footmask") })
        {
            if (!_sprite.LayerMapTryGet((ent.Owner, ent.Comp2), layerId, out var target, false))
                return;

            _sprite.AddLayer((ent.Owner, ent.Comp2), mask, target);
            _sprite.LayerMapSet((ent.Owner, ent.Comp2), key, target);
            ent.Comp1.ClientMarkingLayers.Add(key);
        }
    }

    /// <summary>
    /// A layer that hands a body part's current sprite to a marking's shader as an outline, or null if the part
    /// draws no sprite.
    /// </summary>
    private PrototypeLayerData? Outline(Entity<SpriteComponent> sprite, HumanoidVisualLayers part, string layerId, string parameter)
    {
        if (!_sprite.LayerMapTryGet((sprite.Owner, sprite.Comp), part, out var index, false)
            || _sprite.LayerGetEffectiveRsi((sprite.Owner, sprite.Comp), index) is not { } rsi
            || sprite.Comp[index] is not SpriteComponent.Layer { State.Name: { } state })
        {
            return null;
        }

        return new PrototypeLayerData
        {
            RsiPath = rsi.Path.ToString(),
            State = state,
            CopyToShaderParameters = new PrototypeCopyToShaderParameters
            {
                LayerKey = layerId,
                ParameterTexture = parameter,
                ParameterUV = parameter + "UV",
            },
        };
    }
}
