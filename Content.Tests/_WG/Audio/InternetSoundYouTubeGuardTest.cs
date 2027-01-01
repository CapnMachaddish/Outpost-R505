#nullable enable
using System;
using Content.Server._WG.Audio.InternetSound;
using NUnit.Framework;

namespace Content.Tests._WG.Audio;

[TestFixture]
public sealed class InternetSoundYouTubeGuardTest
{
    private static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(10);

    [TestCase("https://www.youtube.com/watch?v=x", true)]
    [TestCase("https://music.youtube.com/watch?v=x", true)]
    [TestCase("https://youtube.com/watch?v=x", true)]
    [TestCase("https://youtu.be/x", true)]
    [TestCase("https://www.youtube-nocookie.com/embed/x", true)]
    [TestCase("https://soundcloud.com/a/b", false)]
    [TestCase("https://notyoutube.com/watch?v=x", false)]
    [TestCase("https://youtube.com.example.com/x", false)]
    public void RecognisesYouTubeHosts(string url, bool expected)
    {
        Assert.That(InternetSoundYouTubeGuard.IsYouTube(new Uri(url)), Is.EqualTo(expected));
    }

    [TestCase("ERROR: [youtube] abc: Sign in to confirm you\u2019re not a bot. Use --cookies-from-browser", true)]
    [TestCase("ERROR: [youtube] abc: Sign in to confirm you\ufffdre not a bot.", true)]
    [TestCase("ERROR: [youtube] abc: Sign in to confirm your age.", false)]
    [TestCase("ERROR: [youtube] abc: Video unavailable", false)]
    public void RecognisesTheBotCheck(string error, bool expected)
    {
        Assert.That(InternetSoundYouTubeGuard.IsBotCheck(error), Is.EqualTo(expected));
    }

    [Test]
    public void OpenWithoutABlock()
    {
        var guard = new InternetSoundYouTubeGuard();
        var decision = guard.Decide(TimeSpan.FromSeconds(5), cookiesAvailable: true, cookiesAlways: false);
        Assert.Multiple(() =>
        {
            Assert.That(decision.Refuse, Is.False);
            Assert.That(decision.UseCookies, Is.False);
        });

        Assert.That(guard.Decide(TimeSpan.Zero, true, true).UseCookies, Is.True);
    }

    [Test]
    public void BlockRefusesUntilCooldownEnds()
    {
        var guard = new InternetSoundYouTubeGuard();
        var start = TimeSpan.FromHours(1);
        guard.Blocked(start, Cooldown, withCookies: false);

        var during = guard.Decide(start + TimeSpan.FromMinutes(4), false, false);
        Assert.Multiple(() =>
        {
            Assert.That(during.Refuse, Is.True);
            Assert.That(during.Remaining, Is.EqualTo(TimeSpan.FromMinutes(6)));
            Assert.That(guard.Decide(start + Cooldown, false, false).Refuse, Is.False);
        });
    }

    [Test]
    public void CookiesGoThroughABlockUntilTheyAreRefused()
    {
        var guard = new InternetSoundYouTubeGuard();
        var start = TimeSpan.FromHours(1);
        guard.Blocked(start, Cooldown, withCookies: false);

        var withCookies = guard.Decide(start, true, false);
        Assert.Multiple(() =>
        {
            Assert.That(withCookies.Refuse, Is.False);
            Assert.That(withCookies.UseCookies, Is.True);
        });

        guard.Blocked(start + TimeSpan.FromMinutes(1), Cooldown, withCookies: true);
        Assert.That(guard.Decide(start + TimeSpan.FromMinutes(2), true, false).Refuse, Is.True);

        // A later block starts fresh: cookies get another try.
        var later = start + TimeSpan.FromHours(1);
        guard.Blocked(later, Cooldown, withCookies: false);
        Assert.That(guard.Decide(later, true, false).UseCookies, Is.True);
    }

    [Test]
    public void ABlockIsNeverShortenedAndCanBeCleared()
    {
        var guard = new InternetSoundYouTubeGuard();
        guard.Blocked(TimeSpan.Zero, Cooldown, false);
        guard.Blocked(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), false);
        Assert.That(guard.Remaining(TimeSpan.FromMinutes(1)), Is.EqualTo(TimeSpan.FromMinutes(9)));

        guard.Clear();
        Assert.That(guard.Remaining(TimeSpan.FromMinutes(1)), Is.EqualTo(TimeSpan.Zero));
    }

    [Test]
    public void OptionsLoadPluginsOnlyFromTheConfiguredFolder()
    {
        var settings = new InternetSoundDownloader.Settings("yt-dlp", "ffmpeg", 420, 30, 10, 22050, 1, 32,
            PluginDir: @"C:\srv\tools\yt-dlp-plugins", PotProviderUrl: "http://127.0.0.1:4416");
        var options = InternetSoundDownloader.BaseOptions(settings, "socks5://127.0.0.1:1", "cookies.txt");

        Assert.Multiple(() =>
        {
            Assert.That(options.IndexOf("--no-plugin-dirs"), Is.LessThan(options.IndexOf("--plugin-dirs")));
            Assert.That(options[options.IndexOf("--plugin-dirs") + 1], Is.EqualTo(@"C:\srv\tools\yt-dlp-plugins"));
            Assert.That(options, Does.Contain("youtubepot-bgutilhttp:base_url=http://127.0.0.1:4416"));
            Assert.That(options[options.IndexOf("--cookies") + 1], Is.EqualTo("cookies.txt"));
            Assert.That(options[options.IndexOf("--proxy") + 1], Is.EqualTo("socks5://127.0.0.1:1"));
        });

        var bare = InternetSoundDownloader.BaseOptions(new InternetSoundDownloader.Settings("yt-dlp", "ffmpeg",
            420, 30, 10, 22050, 1, 32), "socks5://127.0.0.1:1", null);
        Assert.That(bare, Has.No.Member("--plugin-dirs").And.No.Member("--cookies").And.No.Member("--extractor-args"));
    }
}
