#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.Contracts.Admin;
using Content.Shared._WG.Contracts;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>The admin contracts window keeps a character's standing table clear of what is under it.</summary>
[TestFixture]
[TestOf(typeof(WGContractAdminWindow))]
public sealed class ContractAdminLayoutTest
{
    [Test]
    public async Task StandingTableEndsAboveTheStories()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var window = new WGContractAdminWindow();
            window.OpenCentered();

            var user = Guid.NewGuid();
            var character = new WGContractAdminCharacter { User = user, Player = "Tester", Character = "Jo Marsh", Loaded = true };
            foreach (var (contractor, points) in new[] { ("One", 30), ("Two", 20), ("Three", 10) })
            {
                character.Standing.Add(new WGContractAdminStanding { Contractor = contractor, Points = points, Rank = "Known" });
            }

            // The server sends this only to admins and the character is picked by a click, so both are set directly.
            void Call(string method, params object?[] args) =>
                typeof(WGContractAdminWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, args);
            typeof(WGContractAdminWindow).GetField("_selected", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(window, ((Guid, string)?) (user, character.Character));
            Call("Receive", new WGContractAdminState { Characters = { character } });

            var size = new Vector2(1000, 660);
            window.Measure(size);
            window.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));

            var table = Descendants(window).OfType<GridContainer>().Single(grid => grid.Columns == 5);
            var stories = Descendants(window).OfType<Label>()
                .Single(label => label.Text == Loc.GetString("wg-contract-admin-stories"));
            var last = table.Children.Last();

            Assert.That(table.ChildCount, Is.EqualTo(20), "A header and three rows.");
            Assert.That(last.Size.Y, Is.GreaterThan(0), "The last standing cell should have a height once laid out.");
            Assert.That(stories.GlobalPosition.Y, Is.GreaterThanOrEqualTo(last.GlobalPosition.Y + last.Size.Y),
                "The last standing row runs under the stories.");
            window.Close();
        });

        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;

            foreach (var nested in Descendants(child))
            {
                yield return nested;
            }
        }
    }
}
