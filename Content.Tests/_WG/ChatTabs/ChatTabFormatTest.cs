using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.ChatTabs;
using Content.Shared.Chat;
using NUnit.Framework;

namespace Content.Tests._WG.ChatTabs;

/// <summary>Chat tabs survive being saved to the CVar and read back.</summary>
[TestFixture]
[TestOf(typeof(ChatTab))]
public sealed class ChatTabFormatTest
{
    [Test]
    public void TabsRoundTrip()
    {
        var tabs = new[]
        {
            new ChatTab("All", ChatTab.AllChannels),
            new ChatTab("Close by", ChatChannel.Local | ChatChannel.Whisper | ChatChannel.Emotes),
            new ChatTab("Quiet", ChatChannel.None),
        };

        var saved = ChatTab.Format(tabs);
        Assert.That(saved, Is.EqualTo("All=*|Close by=Local,Whisper,Emotes|Quiet="));

        var read = ChatTab.Parse(saved);
        Assert.That(read, Has.Count.EqualTo(3));
        for (var i = 0; i < tabs.Length; i++)
        {
            Assert.That(read[i].Name, Is.EqualTo(tabs[i].Name));
            Assert.That(read[i].Channels, Is.EqualTo(tabs[i].Channels));
        }
    }

    /// <summary>Every channel but a few is saved as * less those, and reads back the same.</summary>
    [Test]
    public void AllButSomeRoundTrips()
    {
        var saved = ChatTab.Format(new[] { new ChatTab("All", ChatTab.DefaultAllChannels) });
        Assert.That(saved, Is.EqualTo("All=*,-OOC,-DiscordOOC"));
        Assert.That(ChatTab.Parse(saved)[0].Channels, Is.EqualTo(ChatTab.DefaultAllChannels));

        var read = ChatTab.Parse("Most=* , -OOC , -LOOC, -Bogus");
        Assert.That(read[0].Channels, Is.EqualTo(ChatTab.AllChannels & ~(ChatChannel.OOC | ChatChannel.LOOC)));
    }

    /// <summary>A tab's radio channels are saved after its channels, none at all included, and a tab without a pick shows every one.</summary>
    [Test]
    public void RadioPickRoundTrips()
    {
        var saved = ChatTab.Format(new[]
        {
            new ChatTab("Work", ChatChannel.Radio | ChatChannel.Dead, new HashSet<string> { "Traffic", "Medical" }),
            new ChatTab("All", ChatTab.AllChannels, new HashSet<string>()),
            new ChatTab("Radio", ChatChannel.Radio),
        });
        Assert.That(saved, Is.EqualTo("Work=Radio,Dead,~,~Medical,~Traffic|All=*,~|Radio=Radio"));

        var read = ChatTab.Parse(saved);
        Assert.That(read[0].Channels, Is.EqualTo(ChatChannel.Radio | ChatChannel.Dead));
        Assert.That(read[0].Shows(ChatChannel.Radio, "Medical"), Is.True);
        Assert.That(read[0].Shows(ChatChannel.Radio, "Common"), Is.False);
        Assert.That(read[0].Shows(ChatChannel.Dead, null), Is.True);
        Assert.That(read[1].Shows(ChatChannel.Radio, "Common"), Is.False);
        Assert.That(read[1].Shows(ChatChannel.Local, null), Is.True);
        Assert.That(read[2].Radio, Is.Null);
        Assert.That(read[2].Shows(ChatChannel.Radio, "Common"), Is.True);
    }

    /// <summary>A hand-edited or outdated value loses only the parts that can't be read.</summary>
    [Test]
    public void BadEntriesAreSkipped()
    {
        var read = ChatTab.Parse("=Local|NoChannels|Radio = Radio , Bogus|  |Ghosts=Dead");

        Assert.That(read, Has.Count.EqualTo(2));
        Assert.That(read[0].Name, Is.EqualTo("Radio"));
        Assert.That(read[0].Channels, Is.EqualTo(ChatChannel.Radio));
        Assert.That(read[1].Channels, Is.EqualTo(ChatChannel.Dead));
    }

    [Test]
    public void TabCountIsCapped()
    {
        var saved = string.Join('|', new string[ChatTab.MaxTabs + 5].Select((_, i) => $"Tab{i}=OOC"));
        Assert.That(ChatTab.Parse(saved), Has.Count.EqualTo(ChatTab.MaxTabs));
    }

    /// <summary>A name can't hold the save format's separators or run past the length cap.</summary>
    [Test]
    public void NamesAreSanitized()
    {
        Assert.That(ChatTab.SanitizeName("  a|b=c\n "), Is.EqualTo("abc"));
        Assert.That(ChatTab.SanitizeName(new string('x', 40)), Has.Length.EqualTo(ChatTab.MaxNameLength));
        Assert.That(ChatTab.SanitizeName(" | "), Is.Empty);
    }
}
