using System;
using System.Linq;
using Content.Client._WG.Reconnect;
using NUnit.Framework;

namespace Content.Tests._WG.Reconnect;

/// <summary>The engine's and server's reasons are recognized, and every one has its own code.</summary>
[TestFixture]
[TestOf(typeof(JoinFaults))]
public sealed class JoinFaultsTest
{
    // As the engine's refusal reads on the client, see NetPeer.Internal.cs in Lidgren.
    private const string TooMany =
        "Connection failed: We have detected too many connection attempts from you in a short time, and have temporarily blocked you.\n" +
        "Please wait 6 minutes before attempting to connect to this server again.\n" +
        "The duration of this block will be extended if you attempt to connect again before it expired.";

    [TestCase("Connection failed: Failed to establish connection - no response from remote host", JoinFault.NoAnswer)]
    [TestCase("Unable to resolve domain 'example.invalid'", JoinFault.AddressNotFound)]
    [TestCase(TooMany, JoinFault.TooManyTries)]
    [TestCase("Connection failed: Too many connections from your network", JoinFault.TooManyFromNetwork)]
    [TestCase("Connection failed: Server full", JoinFault.ServerFull)]
    [TestCase("Token decryption failed.\nPlease reconnect to this server from the launcher.", JoinFault.KeyChanged)]
    [TestCase("Disconnected: Failed to validate login", JoinFault.LoginRefused)]
    [TestCase("Disconnected: Connection timed out", JoinFault.LostLine)]
    [TestCase("Disconnected: Something this list doesn't know", JoinFault.Other)]
    [TestCase("Response status code does not indicate success: 401 (Unauthorized).", JoinFault.LoginService)]
    [TestCase("Connect denied: You are banned.", JoinFault.Refused)]
    public void RecognizesFailures(string reason, JoinFault expected)
    {
        Assert.That(JoinFaults.OfFailure(reason, null, true, 1), Is.EqualTo(expected));
    }

    [Test]
    public void ARefusalNamesItsCheckAndKeepsItsText()
    {
        var fault = JoinFaults.OfFailure("Connect denied: no response from remote host", "Whitelist", true, 1);
        Assert.That(fault, Is.EqualTo(JoinFault.Refused), "the server's text must not be read as an engine reason");
        Assert.That(JoinFaults.Code(fault, "Whitelist"), Is.EqualTo("WG-REFUSED-WHITELIST"));
        Assert.That(JoinFaults.ShownAsWritten(fault), Is.True);
        Assert.That(JoinFaults.Plain("Connect denied: Not on the list."), Is.EqualTo("Not on the list."));
    }

    [Test]
    public void SilenceAfterManyTriesReadsDifferently()
    {
        const string reason = "Connection failed: Failed to establish connection - no response from remote host";
        Assert.That(JoinFaults.OfFailure(reason, null, false, JoinFaults.ManyTries), Is.EqualTo(JoinFault.NoAnswerManyTries));
    }

    [TestCase("Connection timed out", JoinFault.LostLine)]
    [TestCase("Error in transfer socket", JoinFault.LostFiles)]
    [TestCase("Server shutting down: Restarting for update", JoinFault.Restarting)]
    [TestCase("Another connection has been made with your account.", JoinFault.OtherConnection)]
    [TestCase("Disconnect command used.", JoinFault.Left)]
    [TestCase("You have been kicked. Connection timed out", JoinFault.Other)]
    [TestCase("Retrying connection.", JoinFault.Other)]
    public void RecognizesEnds(string reason, JoinFault expected)
    {
        Assert.That(JoinFaults.OfEnd(reason), Is.EqualTo(expected));
    }

    [Test]
    public void ReadsTheWaitFromTheRefusal()
    {
        Assert.That(JoinFaults.AskedToWait(TooMany), Is.EqualTo(TimeSpan.FromMinutes(6)));
        Assert.That(JoinFaults.AskedToWait("Please wait 6 minutes"), Is.Null);
    }

    [Test]
    public void EveryFaultHasItsOwnCode()
    {
        var codes = Enum.GetValues<JoinFault>().Select(fault => JoinFaults.Code(fault)).ToList();
        Assert.That(codes, Is.Unique);
    }
}
