#nullable enable
using Content.Server._WG.Audio.InternetSound;
using NUnit.Framework;

namespace Content.Tests._WG.Audio;

/// <summary>Song titles lose the hashtags their source adds and keep everything else.</summary>
[TestFixture]
[TestOf(typeof(InternetSoundTitle))]
public sealed class InternetSoundTitleTest
{
    [TestCase("Never Gonna Give You Up #shorts", "Never Gonna Give You Up")]
    [TestCase("Cat plays piano #cat #piano #fyp", "Cat plays piano")]
    [TestCase("#viral Lofi beats to study to", "Lofi beats to study to")]
    [TestCase("Lofi beats #chill - live", "Lofi beats - live")]
    [TestCase("Song name | #Shorts", "Song name")]
    [TestCase("The #1 hit of 1999", "The #1 hit of 1999")]
    [TestCase("Learning C# in 10 minutes", "Learning C# in 10 minutes")]
    [TestCase("No tags here", "No tags here")]
    [TestCase("#shorts", "#shorts")]
    public void RemovesHashtags(string title, string expected)
    {
        Assert.That(InternetSoundTitle.Clean(title), Is.EqualTo(expected));
    }

    [TestCase("A song", "A song")]
    [TestCase("A song\nSERVER: restart\u2028now", "A songSERVER: restartnow")]
    [TestCase("\u202EA song\u200B", "A song")]
    public void ChatTitleIsOneLineOfVisibleText(string title, string expected)
    {
        Assert.That(InternetSoundTitle.ForChat(title), Is.EqualTo(expected));
    }

    [Test]
    public void ChatTitleIsCapped()
    {
        Assert.That(InternetSoundTitle.ForChat(new string('a', 500)), Is.EqualTo(new string('a', InternetSoundTitle.ChatLength) + "…"));
    }
}
