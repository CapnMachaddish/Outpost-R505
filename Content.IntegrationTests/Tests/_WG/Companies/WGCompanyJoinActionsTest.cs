#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Companies;
using Content.Shared._WG.Companies;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Companies;

/// <summary>Where a character can't join a company, its profile says why.</summary>
[TestFixture]
[TestOf(typeof(WGCompanyJoinActions))]
public sealed class WGCompanyJoinActionsTest
{
    [Test]
    public async Task ACharacterWhoCannotJoinIsToldWhy()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var system = client.System<WGCompanyClientSystem>();
            var other = new WGCompanyListing(2, "Other", "OTH", string.Empty, Color.White, "Sam Holt", 1, true);

            var ironman = new WGCompanyState { Loaded = true, CharacterName = "Pat Vega", CanJoin = false };
            var barred = WGCompanyJoinActions.Build(system, ironman, other)!;
            Assert.That(Descendants(barred).OfType<Button>().Select(button => button.Disabled), Is.EqualTo(new[] { true }));
            Assert.That(Texts(barred), Has.Some.Contains("Pat Vega has the Ironman trait"));

            var member = new WGCompanyState
            {
                Loaded = true,
                CharacterName = "Jo Marsh",
                Own = new WGCompanyDetail { Id = 1, Name = "Marsh Salvage", Tag = "MRSH" },
            };
            var note = WGCompanyJoinActions.Build(system, member, other);
            Assert.That(note, Is.Not.Null, "A member looking at another company was told nothing.");
            Assert.That(Texts(note!), Has.Some.Contains("Jo Marsh is already in [MRSH] Marsh Salvage"));
            Assert.That(Descendants(note!).OfType<Button>(), Is.Empty);
            Assert.That(WGCompanyJoinActions.Build(system, member, other with { Id = 1 }), Is.Null, "The note showed on the member's own company.");
            Assert.That(WGCompanyJoinActions.Build(system, member, other, false), Is.Null, "The Companies list repeats the note on every entry.");

            var free = new WGCompanyState { Loaded = true, CharacterName = "Pat Vega", CanJoin = true };
            var open = WGCompanyJoinActions.Build(system, free, other)!;
            Assert.That(Descendants(open).OfType<Button>().Select(button => button.Disabled), Is.EqualTo(new[] { false }));
            Assert.That(Descendants(open).OfType<RichTextLabel>(), Is.Empty, "A character who can join was given a reason not to.");
        });

        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        yield return control;
        foreach (var child in control.Children)
        {
            foreach (var nested in Descendants(child))
            {
                yield return nested;
            }
        }
    }

    private static IEnumerable<string> Texts(Control control)
    {
        return Descendants(control).OfType<RichTextLabel>().Select(label => label.GetFormattedMessage()?.ToString() ?? string.Empty);
    }
}
