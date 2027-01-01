#nullable enable
using System.Linq;
using Content.Client.Lobby.UI;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.CharacterDelete;

/// <summary>The button that confirms deleting a character can't be pressed until its countdown is over.</summary>
[TestFixture]
[TestOf(typeof(CharacterPickerButton))]
public sealed class CharacterDeleteDelayTest
{
    [Test]
    public async Task ConfirmUnlocksAfterThreeSeconds()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var button = new CharacterPickerButton(client.EntMan, client.ResolveDependency<IPrototypeManager>(), new ButtonGroup(),
                HumanoidCharacterProfile.DefaultWithSpecies(), false);
            var delete = Find(button, "DeleteButton");
            var confirm = Find(button, "ConfirmDeleteButton");
            Assert.That(delete.Visible, Is.True);
            Assert.That(confirm.Visible, Is.False);

            button.WgAskDelete();
            Assert.That(delete.Visible, Is.False);
            Assert.That(confirm.Visible, Is.True);
            Assert.That(confirm.Disabled, Is.True, "The confirm button can be pressed at once.");
            Assert.That(confirm.Text, Does.Contain("3"));

            button.WgWaitDelete(1.5f);
            Assert.That(confirm.Disabled, Is.True, "The confirm button unlocked early.");
            Assert.That(confirm.Text, Does.Contain("2"));

            button.WgWaitDelete(1.6f);
            Assert.That(confirm.Disabled, Is.False, "The confirm button never unlocked.");
            Assert.That(confirm.Text, Does.Not.Contain("("));
        });

        await pair.CleanReturnAsync();
    }

    private static Button Find(Control parent, string name)
    {
        return Search(parent, name) as Button ?? throw new InvalidOperationException($"No button named {name}.");
    }

    private static Control? Search(Control parent, string name)
    {
        return parent.Name == name ? parent : parent.Children.Select(child => Search(child, name)).FirstOrDefault(found => found != null);
    }
}