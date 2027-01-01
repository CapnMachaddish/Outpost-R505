#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.MentorHelp;
using Content.Client._WG.ShipAccess;
using Content.Shared._WG.MentorHelp;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.MentorHelp;

/// <summary>The Mentor Help queue shows the whole name of whoever holds the selected question.</summary>
[TestFixture]
[TestOf(typeof(MentorHelpWindow))]
public sealed class MentorHelpHeaderTest
{
    // As long as a username can be, without a space to break it at.
    private const string LongName = "Bartholomew_Montgomery-Harringto";

    [Test]
    public async Task ClaimedByShowsTheWholeName()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var loc = client.ResolveDependency<ILocalizationManager>();
        MentorHelpWindow window = default!;

        await client.WaitPost(() =>
        {
            window = new MentorHelpWindow();
            window.OpenCentered();
        });

        foreach (var name in new[] { "Ann", LongName })
        {
            await client.WaitPost(() =>
            {
                window.SetState(new MentorHelpWindowState
                {
                    Responder = true,
                    Staff = true,
                    Tickets = new[]
                    {
                        new MentorHelpTicketView { Id = 1234, Status = MentorTicketStatus.Claimed, Asker = "Urist", ClaimedBy = name },
                    },
                });
                Assert.That(window.ShowTicket(1234));
            });
            await pair.RunTicksSync(5);

            await client.WaitAssertion(() =>
            {
                var text = loc.GetString("wg-mhelp-header-claimed", ("id", 1234), ("state", loc.GetString("wg-mhelp-state-claimed")), ("mentor", name));
                var header = Descendants(window).OfType<Label>().Single(label => label.VisibleInTree && label.Text == text);

                // A plain label has one line; the text's width is what it asks for when it doesn't clip.
                var lines = (header as WGWrappedLabel)?.Lines ?? new[] { text };
                Assert.That(string.Concat(lines).Replace(" ", ""), Is.EqualTo(text.Replace(" ", "")), "Every letter is on a line.");
                foreach (var line in lines)
                {
                    var alone = new Label { Text = line };
                    window.AddChild(alone);
                    alone.Measure(Vector2Helpers.Infinity);
                    var needed = alone.DesiredSize;
                    alone.Orphan();
                    Assert.That(needed.X, Is.LessThanOrEqualTo(header.Width + 1), $"\"{line}\" is cut off.");
                    Assert.That(header.Height + 1, Is.GreaterThanOrEqualTo(needed.Y), $"\"{line}\" has no room.");
                }

                Assert.That(header.DesiredSize.Y, Is.LessThanOrEqualTo(header.Height + 1), "All the lines have room.");
                var below = header.Parent!.GetChild(header.GetPositionInParent() + 1);
                Assert.That(below.Position.Y, Is.GreaterThanOrEqualTo(header.Position.Y + header.Height - 1), "The asker's name is under it.");
            });
        }

        await client.WaitPost(() => window.Close());
        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => new[] { child }.Concat(Descendants(child)));
    }
}
