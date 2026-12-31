using System.Security.Cryptography;
using System.Text;
using Content.Server.Database;
using Robust.Shared.Network;

namespace Content.Server._WG.Feedback;

/// <summary>
/// The last report stored for each player, so that a client that never heard the answer can send it again and be told its
/// number.
/// </summary>
public sealed class FeedbackReceipts
{
    private readonly Dictionary<NetUserId, (Guid Key, string Text, int Id)> _last = new();

    /// <summary>The number of this report if it is already stored. A report changed since counts as another.</summary>
    public int? Find(NetUserId user, Guid key, WolfgateFeedbackReport report)
    {
        return key != Guid.Empty && _last.TryGetValue(user, out var last) && last.Key == key && last.Text == TextOf(report)
            ? last.Id
            : null;
    }

    public void Add(NetUserId user, Guid key, WolfgateFeedbackReport report, int id)
    {
        if (key != Guid.Empty)
            _last[user] = (key, TextOf(report), id);
    }

    private static string TextOf(WolfgateFeedbackReport report)
    {
        // None of these can hold a NUL: it is taken out of whatever the client sends.
        var text = string.Join('\0', report.Kind, report.Category, report.Severity, report.Title, report.Description, report.Steps, report.Expected);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
