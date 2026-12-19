using Content.Client.Clothing;
using Content.Client.Items.Systems;
using Content.Shared._WG.Gags;
using Content.Shared.Clothing;
using Content.Shared.Hands;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.Client._WG.Gags;

/// <summary>Adds the glowing partner of each in-hand and worn layer, before the item's colours tint them.</summary>
public sealed partial class WGGlowPartnerLayersSystem : EntitySystem
{
    [Dependency] private IResourceCache _resources = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGGlowPartnerLayersComponent, GetInhandVisualsEvent>(OnGetInhandVisuals,
            after: [typeof(ItemSystem)], before: [typeof(WGGagsSystem)]);
        SubscribeLocalEvent<WGGlowPartnerLayersComponent, GetEquipmentVisualsEvent>(OnGetEquipmentVisuals,
            after: [typeof(ClientClothingSystem)], before: [typeof(WGGagsSystem)]);
    }

    private void OnGetInhandVisuals(EntityUid uid, WGGlowPartnerLayersComponent comp, GetInhandVisualsEvent args)
    {
        AddPartners(comp, args.Layers);
    }

    private void OnGetEquipmentVisuals(EntityUid uid, WGGlowPartnerLayersComponent comp, GetEquipmentVisualsEvent args)
    {
        AddPartners(comp, args.Layers);
    }

    private void AddPartners(WGGlowPartnerLayersComponent comp, List<(string, PrototypeLayerData)> layers)
    {
        var count = layers.Count;
        for (var i = 0; i < count; i++)
        {
            var (key, layer) = layers[i];
            if (layer.RsiPath is not { } rsiPath || layer.State is not { } state || state.EndsWith(comp.Suffix))
                continue;

            var partner = state + comp.Suffix;
            var path = SpriteSpecifierSerializer.TextureRoot / rsiPath;
            if (!_resources.TryGetResource<RSIResource>(path, out var rsi) || !rsi.RSI.TryGetState(partner, out _))
                continue;

            layers.Add(($"{key}-glow", new PrototypeLayerData
            {
                RsiPath = rsiPath,
                State = partner,
                Shader = comp.Shader,
                Scale = layer.Scale,
                Rotation = layer.Rotation,
                Offset = layer.Offset,
                Visible = layer.Visible,
                Color = layer.Color,
            }));
        }
    }
}
