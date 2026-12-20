using System.Linq;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Shared._WG.ChatInput;
using Content.Shared.Chat;
using NUnit.Framework;

namespace Content.Tests._WG.ChatInput;

/// <summary>The one order the channel selector's columns and the composer's list share.</summary>
[TestFixture]
[TestOf(typeof(WGChatChannelOrder))]
public sealed class WGChatChannelOrderTest
{
    private const ChatSelectChannel Everything = (ChatSelectChannel) uint.MaxValue;

    [Test]
    public void EveryChannelOfTheSelectorHasAPlace()
    {
        var listed = WGChatChannelOrder.Build(Everything, new string[0]).Select(e => e.Channel).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(listed, Is.EquivalentTo(ChannelSelectorPopup.ChannelSelectorOrder),
                "A channel in the selector's cycle order is missing from the shared order, or the other way round.");
            Assert.That(listed, Is.Unique);
        });
    }

    [Test]
    public void TheOutOfCharacterGroupSitsUnderSubtleAndRadioStandsBeside()
    {
        var entries = WGChatChannelOrder.Build(Everything, new[] { "Engineering", "Medical" });

        var first = entries.Where(e => e.Column == 0).Select(e => e.Channel).ToArray();
        var second = entries.Where(e => e.Column == 1).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(new[]
            {
                ChatSelectChannel.Local, ChatSelectChannel.Whisper, ChatSelectChannel.Emotes, ChatSelectChannel.Subtle,
                ChatSelectChannel.LOOC, ChatSelectChannel.SubtleOOC,
                ChatSelectChannel.OOC, ChatSelectChannel.Dead, ChatSelectChannel.Admin, ChatSelectChannel.Event,
                ChatSelectChannel.Mentor,
            }));
            Assert.That(entries.Where(e => e.StartsGroup).Select(e => e.Channel), Is.EqualTo(new[]
            {
                ChatSelectChannel.LOOC, ChatSelectChannel.OOC, ChatSelectChannel.CollectiveMind,
            }));
            Assert.That(second.Select(e => (e.Channel, e.Radio)), Is.EqualTo(new (ChatSelectChannel, string)[]
            {
                (ChatSelectChannel.Radio, null),
                (ChatSelectChannel.Radio, "Engineering"),
                (ChatSelectChannel.Radio, "Medical"),
                (ChatSelectChannel.CollectiveMind, null),
            }));
            Assert.That(entries.All(e => e.Column is 0 or 1), Is.True);
        });
    }

    [Test]
    public void OnlyUsableChannelsAreListedAndAGroupStillStartsWithAGap()
    {
        // No LOOC or SOOC: OOC starts its group, and Local never has a gap above it.
        var entries = WGChatChannelOrder.Build(ChatSelectChannel.Local | ChatSelectChannel.OOC | ChatSelectChannel.Dead, new[] { "Engineering" });

        Assert.Multiple(() =>
        {
            Assert.That(entries.Select(e => e.Channel), Is.EqualTo(new[] { ChatSelectChannel.Local, ChatSelectChannel.OOC, ChatSelectChannel.Dead }));
            Assert.That(entries.Select(e => e.StartsGroup), Is.EqualTo(new[] { false, true, false }));
            Assert.That(entries.Any(e => e.Radio != null), Is.False, "Radio channels are only listed with Radio.");
        });
    }

    [Test]
    public void ALongRadioListStartsAnotherColumn()
    {
        var radios = Enumerable.Range(0, 7).Select(i => $"Channel{i}").ToArray();
        var entries = WGChatChannelOrder.Build(ChatSelectChannel.Local | ChatSelectChannel.Radio, radios, maxRadioRows: 4);

        Assert.Multiple(() =>
        {
            // Radio and seven channels, four rows to a column.
            Assert.That(entries.Count(e => e.Column == 1), Is.EqualTo(4));
            Assert.That(entries.Count(e => e.Column == 2), Is.EqualTo(4));
            Assert.That(entries.Where(e => e.Radio != null).Select(e => e.Radio), Is.EqualTo(radios), "The radio channels keep the order they came in.");
            Assert.That(entries.Where(e => e.Column > 0).Any(e => e.StartsGroup), Is.False);
        });
    }
}
