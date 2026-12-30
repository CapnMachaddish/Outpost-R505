#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Tests._WG.EngineCompat;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Robust.Client.ResourceManagement;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.IntegrationTests.Tests._WG.ToySprites;

/// <summary>
/// A worn layer that names no sprite of its own is drawn from the item's sprite RSI, not its clothing one, so the
/// state it asks for has to be there.
/// </summary>
[TestFixture]
public sealed class WornLayerArtTest
{
    [Test]
    public async Task WornLayersFindTheirStateTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var prototypes = client.ResolveDependency<IPrototypeManager>();
            var cache = client.ResolveDependency<IResourceCache>();
            var factory = client.EntMan.ComponentFactory;
            var slots = prototypes.Index<InventoryTemplatePrototype>("human").Slots;
            var missing = new List<string>();

            foreach (var proto in prototypes.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || pair.IsTestPrototype(proto)
                    || !proto.TryComp<ClothingComponent>(out var clothing, factory))
                    continue;

                var visuals = clothing.ClothingVisuals;
                foreach (var slot in slots)
                {
                    // Only the slots the item fits: inherited visuals for another slot are never drawn.
                    if ((clothing.Slots & slot.SlotFlags) == 0
                        || !visuals.TryGetValue(slot.Name, out var layers))
                        continue;

                    foreach (var layer in layers)
                    {
                        if (layer.State is not { } state || layer.TexturePath != null)
                            continue;

                        var rsi = layer.RsiPath is { } path
                            ? cache.GetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / path).RSI
                            : WGPrototypeRsi.BaseRsi(prototypes, cache, proto);
                        if (rsi == null || !rsi.TryGetState(state, out _))
                            missing.Add($"{proto.ID}: {slot.Name} {state}");
                    }
                }
            }

            Assert.That(missing, Is.Empty, "Worn layers whose state isn't in the RSI they are drawn from.");
        });

        await pair.CleanReturnAsync();
    }
}
