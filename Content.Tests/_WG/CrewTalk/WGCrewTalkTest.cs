using System;
using Content.Shared._WG.CrewTalk;
using NUnit.Framework;
using Robust.Shared.Network;

namespace Content.Tests._WG.CrewTalk;

/// <summary>An exchange stops a player who isn't answered, and ends at its length or when the host stops it.</summary>
[TestFixture]
[TestOf(typeof(WGCrewTalk))]
public sealed class WGCrewTalkTest
{
    [Test]
    public void AskingWaitsForAnAnswer()
    {
        var talk = new WGCrewTalk();
        for (var i = 0; i < WGCrewTalk.MaximumUnanswered; i++)
            Assert.That(talk.Ask(), Is.EqualTo(WGCrewTalkRefusal.None));
        Assert.That(talk.Ask(), Is.EqualTo(WGCrewTalkRefusal.Unanswered));

        Assert.That(talk.Answer(), Is.EqualTo(WGCrewTalkRefusal.None));
        Assert.That(talk.Ask(), Is.EqualTo(WGCrewTalkRefusal.None));
    }

    [Test]
    public void WaitingOnThreeCrewsStopsAFourth()
    {
        var host = new NetUserId(Guid.NewGuid());
        var talk = new WGCrewTalk();
        talk.SetHost(host);
        Assert.That(talk.Ask(WGCrewTalk.MaximumWaiting), Is.EqualTo(WGCrewTalkRefusal.TooManyCrews));
        Assert.That(talk.WaitsOn(host), Is.False);

        // An answered exchange counts again once the player asks something new; one already waiting takes more.
        talk.Ask();
        talk.Answer();
        Assert.That(talk.Ask(WGCrewTalk.MaximumWaiting), Is.EqualTo(WGCrewTalkRefusal.TooManyCrews));
        talk.Ask();
        Assert.That(talk.WaitsOn(host), Is.True);
        Assert.That(talk.Ask(WGCrewTalk.MaximumWaiting), Is.EqualTo(WGCrewTalkRefusal.None));

        // Nobody can answer a full exchange, so it isn't waited on.
        while (talk.Lines < WGCrewTalk.MaximumLines - 1)
            talk.Answer();
        talk.Ask();
        Assert.That(talk.Unanswered, Is.Positive);
        Assert.That(talk.WaitsOn(host), Is.False);
    }

    [Test]
    public void ANewHostStartsAfresh()
    {
        var first = new NetUserId(Guid.NewGuid());
        var second = new NetUserId(Guid.NewGuid());
        var talk = new WGCrewTalk();
        talk.SetHost(first);
        for (var i = 0; i < WGCrewTalk.MaximumUnanswered; i++)
            talk.Ask();
        talk.SetHost(first);
        Assert.That(talk.Ask(), Is.EqualTo(WGCrewTalkRefusal.Unanswered));

        Assert.That(talk.WaitsOn(second), Is.False, "The new host never got the questions.");
        talk.SetHost(second);
        Assert.That(talk.Ask(), Is.EqualTo(WGCrewTalkRefusal.None));

        talk.Stop();
        talk.SetHost(first);
        Assert.That(talk.Ask(), Is.EqualTo(WGCrewTalkRefusal.Stopped));
    }

    [Test]
    public void ExchangesEnd()
    {
        var talk = new WGCrewTalk();
        for (var i = 0; i < WGCrewTalk.MaximumLines; i++)
            Assert.That(talk.Answer(), Is.EqualTo(WGCrewTalkRefusal.None));
        Assert.That(talk.Ask(), Is.EqualTo(WGCrewTalkRefusal.Full));

        var stopped = new WGCrewTalk();
        stopped.Ask();
        stopped.Stop();
        Assert.That(stopped.Ask(), Is.EqualTo(WGCrewTalkRefusal.Stopped));
        Assert.That(stopped.Answer(), Is.EqualTo(WGCrewTalkRefusal.Stopped));
        Assert.That(stopped.Unanswered, Is.Zero, "A stopped exchange isn't one the player waits on.");
    }
}
