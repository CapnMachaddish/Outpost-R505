using Content.Client.Viewport;
using Content.Shared._WG.CCVar;

namespace Content.Client._WG.Feedback;

// The moment a report is about: when its form was opened, or when the player began to write if the empty form had been open
// for a while. Whatever takes time waits for a pause in the typing.
public sealed partial class FeedbackUIController
{
    /// <summary>How long after the last change to the form the player counts as having paused.</summary>
    private static readonly TimeSpan TypingPause = TimeSpan.FromSeconds(0.6);

    private static readonly TimeSpan LookInterval = TimeSpan.FromSeconds(0.5);

    private Guid _moment;
    // By the clock of the log.
    private DateTime _opened;
    private DateTime _pictured;

    // There is text in the form, and the moment is the one it is about.
    private bool _writing;
    private TimeSpan _typed;
    private TimeSpan _nextLook;

    // What is still to be taken anew for the moment, at the next pause.
    private bool _infoDue;
    private bool _pictureDue;
    // Drawn frames until the world is drawn as before, once the picture has been taken.
    private int _releaseIn;

    /// <summary>How long after an empty form was opened the player can begin to write without its moment starting anew.</summary>
    public TimeSpan FreshFor { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>The id of the moment that a report sent now would name.</summary>
    public Guid Moment => _moment;

    private void BeginMoment()
    {
        _moment = Guid.NewGuid();
        _opened = _log.Now;
        _feedback?.Open(_moment);
    }

    private void OnEdited()
    {
        _typed = _timing.RealTime;
        if (!_writing)
            CheckWriting();
    }

    /// <summary>Sees whether the player has begun to write, which starts the moment anew if the form was opened too long ago.</summary>
    private void CheckWriting()
    {
        if (_window == null)
            return;

        var writing = _window.Read().HasText;
        if (writing == _writing)
            return;

        _writing = writing;
        if (!writing)
            return;

        var now = _log.Now;
        if (now - _opened >= FreshFor)
        {
            BeginMoment();
            _infoDue = true;
        }

        if (now - _pictured >= FreshFor)
        {
            // The old one shows something else. It goes now, in case the report is sent before there is another.
            _capture++;
            _screenshot = null;
            _pictureDue = true;
        }
    }

    /// <summary>Does what waited for a pause: one thing a frame.</summary>
    private void UpdateForm()
    {
        if (_window == null)
            return;

        var now = _timing.RealTime;
        if (now >= _nextLook)
        {
            _nextLook = now + LookInterval;
            CheckWriting();
        }

        var paused = now - _typed >= TypingPause;
        if (paused && _infoDue)
        {
            _infoDue = false;
            _info = GatherInfo();
        }
        else if (paused && _pictureDue)
        {
            _pictureDue = false;
            TakeWorldPicture();
        }
        else if (now >= _nextDraft && (paused || now >= _nextDraft + DraftPatience))
        {
            _nextDraft = now + DraftInterval;
            KeepDraft();
        }
    }

    /// <summary>
    /// A screenshot of the game without the interface, so that the form isn't in it and doesn't have to vanish for it.
    /// There is none in the lobby.
    /// </summary>
    private void TakeWorldPicture()
    {
        if (!_cfg.GetCVar(FeedbackCVars.Screenshots) || _state.CurrentState is not IMainViewportState state)
        {
            _window?.SetScreenshotReady(false);
            return;
        }

        HoldPlainView();
        _releaseIn = OpenDelayFrames;
        _pictured = _log.Now;
        var capture = ++_capture;
        state.Viewport.Viewport.Screenshot(image => OnScreenshot(image, capture, true));
    }
}
