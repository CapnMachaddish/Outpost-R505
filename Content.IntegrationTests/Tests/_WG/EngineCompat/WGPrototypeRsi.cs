#nullable enable
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.IntegrationTests.Tests._WG.EngineCompat;

/// <summary>Reads a prototype's base sprite RSI on the client, which engine v297 no longer resolves for test prototypes.</summary>
public static class WGPrototypeRsi
{
    /// <summary>Loads the RSI named by the prototype's sprite <c>sprite</c> field, the one <c>SpriteComponent.BaseRSI</c> holds.</summary>
    public static RSI? BaseRsi(IPrototypeManager prototypes, IResourceCache cache, EntityPrototype prototype)
    {
        if (!prototypes.GetPrototypeData(prototype).TryGetValue("Sprite", out var sprite)
            || !sprite.TryGet<ValueDataNode>("sprite", out var path)
            || string.IsNullOrWhiteSpace(path.Value))
            return null;

        return cache.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / path.Value, out var rsi)
            ? rsi.RSI
            : null;
    }
}
