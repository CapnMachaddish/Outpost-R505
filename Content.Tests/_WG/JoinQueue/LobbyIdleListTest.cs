using System;
using Content.Server._WG.JoinQueue;
using NUnit.Framework;
using Robust.Shared.Network;

namespace Content.Tests._WG.JoinQueue;

/// <summary>Who is warned and who is removed from the lobby for the join queue.</summary>
[TestFixture]
[TestOf(typeof(LobbyIdleList))]
public sealed class LobbyIdleListTest
{
    private static readonly NetUserId A = new(Guid.NewGuid());
    private static readonly NetUserId B = new(Guid.NewGuid());
    private static readonly NetUserId C = new(Guid.NewGuid());
    private static readonly TimeSpan Limit = Min(10);
    private static readonly TimeSpan Notice = Min(1);

    private static TimeSpan Min(double minutes) => TimeSpan.FromMinutes(minutes);

    [Test]
    public void WarnedAMinuteBeforeRemoval()
    {
        var list = new LobbyIdleList();
        list.Enter(A, Min(0));

        Check(list, 8.9, 1, warn: [], remove: []);
        Check(list, 9, 1, warn: [A], remove: []);
        Check(list, 9.9, 1, warn: [], remove: []);
        Check(list, 10, 1, warn: [], remove: [A]);
    }

    [Test]
    public void LongIdlePlayerIsStillWarnedFirst()
    {
        var list = new LobbyIdleList();
        list.Enter(A, Min(0));

        Check(list, 40, 0, warn: [], remove: []);
        Check(list, 41, 1, warn: [A], remove: []);
        // The queue empties, so the warning is void.
        Check(list, 41.5, 0, warn: [], remove: []);
        Check(list, 60, 1, warn: [A], remove: []);
        Check(list, 61, 1, warn: [], remove: [A]);
    }

    [Test]
    public void OnlyTheLongestIdleMakeRoom()
    {
        var list = new LobbyIdleList();
        list.Enter(A, Min(2));
        list.Enter(B, Min(0));
        list.Enter(C, Min(1));

        Check(list, 20, 2, warn: [B, C], remove: []);
        Check(list, 21, 2, warn: [], remove: [B, C]);
    }

    [Test]
    public void ActivityRestartsTheClock()
    {
        var list = new LobbyIdleList();
        list.Enter(A, Min(0));
        Check(list, 9.5, 1, warn: [A], remove: []);

        list.Active(A, Min(10));
        // Still being in the lobby is no activity.
        list.Enter(A, Min(15));
        Assert.That(list.IdleFor(A, Min(15)), Is.EqualTo(Min(5)));
        Check(list, 18.9, 1, warn: [], remove: []);
        Check(list, 19, 1, warn: [A], remove: []);

        list.Leave(A);
        Assert.That(list.IdleFor(A, Min(20)), Is.Null);
        Check(list, 30, 1, warn: [], remove: []);
    }

    private static void Check(LobbyIdleList list, double at, int needed, NetUserId[] warn, NetUserId[] remove)
    {
        var picked = list.Review(Min(at), Limit, Notice, needed);
        Assert.That(picked.Warn, Is.EquivalentTo(warn), $"warned at {at} minutes");
        Assert.That(picked.Remove, Is.EquivalentTo(remove), $"removed at {at} minutes");
    }
}
