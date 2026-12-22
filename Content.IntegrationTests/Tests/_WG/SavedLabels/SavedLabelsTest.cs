#nullable enable
using Content.Shared._WG.SavedLabels;
using Content.Shared.Labels;
using Content.Shared.Labels.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.SavedLabels;

/// <summary>A hand labeler saves the label it is set to once, up to its limit, and forgets it on request.</summary>
[TestFixture]
[TestOf(typeof(WGSavedLabelsSystem))]
public sealed class SavedLabelsTest
{
    private const string Labeler = "HandLabeler";

    [Test]
    public async Task LabelerKeepsLabels()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var labeler = entMan.SpawnAttachedTo(Labeler, map.GridCoords);
            var saved = entMan.GetComponent<WGSavedLabelsComponent>(labeler);
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            void Send(BoundUserInterfaceMessage message)
            {
                message.Actor = user;
                message.UiKey = HandLabelerUiKey.Key;
                message.Entity = entMan.GetNetEntity(labeler);
                entMan.EventBus.RaiseLocalEvent(labeler, (object) message, true);
            }

            Send(new WGSaveLabelMessage());
            Assert.That(saved.Labels, Is.Empty, "It saved an empty label.");

            Send(new HandLabelerLabelChangedMessage("Bicaridine"));
            Send(new WGSaveLabelMessage());
            Send(new WGSaveLabelMessage());
            Assert.That(saved.Labels, Is.EqualTo(new[] { "Bicaridine" }), "It should save a label once.");

            for (var i = 0; i < saved.MaxLabels + 5; i++)
            {
                Send(new HandLabelerLabelChangedMessage($"Label {i}"));
                Send(new WGSaveLabelMessage());
            }

            Assert.That(saved.Labels, Has.Count.EqualTo(saved.MaxLabels), "It saved more labels than it holds.");

            Send(new WGForgetLabelMessage("Bicaridine"));
            Assert.That(saved.Labels, Does.Not.Contain("Bicaridine"), "It kept a label it was told to forget.");

            entMan.DeleteEntity(labeler);
            entMan.DeleteEntity(user);
        });

        await pair.CleanReturnAsync();
    }
}
