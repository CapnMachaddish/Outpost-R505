using Content.Shared._WG.Feedback;
using Robust.Shared.Log;
using Serilog.Events;

namespace Content.Server._WG.Feedback;

/// <summary>Keeps the server's warnings and errors, so that a report can carry what went wrong around its moment.</summary>
public sealed class FeedbackLogBuffer : ILogHandler
{
    private const int MaxLines = 1500;
    private const int MaxBytes = 4 * 1024 * 1024;

    private readonly FeedbackLogStore _store = new(MaxLines, MaxBytes, DateTime.UtcNow);

    // Called from any thread.
    public void Log(string sawmillName, LogEvent message)
    {
        if (message.Level < LogEventLevel.Warning)
            return;

        var text = message.RenderMessage();
        if (message.Exception != null)
            text += "\n" + message.Exception;

        var level = message.Level switch
        {
            LogEventLevel.Warning => FeedbackLogStore.Warning,
            LogEventLevel.Error => FeedbackLogStore.Error,
            _ => FeedbackLogStore.Fatal,
        };

        _store.Add(level, sawmillName, text, message.Timestamp.UtcDateTime);
    }

    /// <summary>What was logged in the window of a report that ends now. See <see cref="FeedbackLogStore.Read"/>.</summary>
    public FeedbackLogSlice Read(DateTime? moment, FeedbackWhen when, int minutes)
    {
        return _store.Read(moment, when, minutes, () => DateTime.UtcNow);
    }
}
