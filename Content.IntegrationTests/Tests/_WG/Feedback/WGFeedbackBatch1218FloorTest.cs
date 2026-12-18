using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Tiles;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>A floor tile goes onto damaged plating as it does onto sound plating (report 2224).</summary>
[TestFixture]
[TestOf(typeof(FloorTileSystem))]
public sealed class WGFeedbackBatch1218FloorTest : InteractionTest
{
    [TestCase(Plating)]
    [TestCase("PlatingDamaged")]
    public async Task FloorGoesOnPlating(string plating)
    {
        await SetTile(plating);
        await InteractUsing(FloorItem);
        await AssertTile(Floor);
    }
}
