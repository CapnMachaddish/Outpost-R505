#nullable enable
using System;
using Content.Client._WG.Audio.InternetSound;
using Content.Server._WG.Audio.InternetSound;
using Content.Shared._WG.CCVar;
using NUnit.Framework;

namespace Content.Tests._WG.Audio;

/// <summary>Only songs from a listed site get a link, and the confirm window names the site the link goes to.</summary>
[TestFixture]
[TestOf(typeof(InternetSoundLinkHosts))]
public sealed class InternetSoundLinkHostsTest
{
    [TestCase("https://www.youtube.com/watch?v=abc", true)]
    [TestCase("https://youtu.be/abc", true)]
    [TestCase("https://artist.bandcamp.com/track/song", true)]
    [TestCase("https://SoundCloud.com/artist/song", true)]
    [TestCase("https://example.com/song.mp3", false)]
    [TestCase("https://notyoutube.com/watch?v=abc", false)]
    [TestCase("https://youtube.com.example.com/watch", false)]
    [TestCase("https://youtube.com@example.com/watch", false)]
    [TestCase("https://example.com/youtube.com", false)]
    public void DefaultListTakesOnlyMusicSites(string url, bool allowed)
    {
        Assert.That(InternetSoundLinkHosts.Allows(InternetSoundCVars.LinkHosts.DefaultValue, new Uri(url)), Is.EqualTo(allowed));
    }

    [Test]
    public void EmptyListAllowsNothing()
    {
        Assert.That(InternetSoundLinkHosts.Allows(" , ", new Uri("https://youtube.com/watch?v=abc")), Is.False);
    }

    [TestCase("https://youtube.com/watch?v=abc", "youtube.com")]
    [TestCase("https://user@example.com:443/song", "example.com")]
    [TestCase("https://[2606:4700:4700::1111]/audio", "[2606:4700:4700::1111]")]
    [TestCase("https://[2606:4700:4700::1111]:443/audio", "[2606:4700:4700::1111]")]
    [TestCase("http://example.com/song", null)]
    public void ConfirmWindowNamesTheHost(string url, string? host)
    {
        Assert.That(InternetSoundLinkSystem.HttpsHost(url), Is.EqualTo(host));
    }
}
