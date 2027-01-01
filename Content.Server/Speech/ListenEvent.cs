using Content.Shared._EinsteinEngines.Language; // WOLFGATE: a relay keeps the language speech was heard in

namespace Content.Server.Speech;

public sealed class ListenEvent : EntityEventArgs
{
    public readonly string Message;
    public readonly EntityUid Source;

    // WOLFGATE START: the language it was spoken in, so a relay such as a telephone keeps it; null if unknown
    public readonly LanguagePrototype? Language;

    public ListenEvent(string message, EntityUid source, LanguagePrototype? language = null)
    // public ListenEvent(string message, EntityUid source)
    // WOLFGATE END
    {
        Message = message;
        Source = source;
        Language = language; // WOLFGATE: a relay keeps the language speech was heard in
    }
}

public sealed class ListenAttemptEvent : CancellableEntityEventArgs
{
    public readonly EntityUid Source;

    public ListenAttemptEvent(EntityUid source)
    {
        Source = source;
    }
}
