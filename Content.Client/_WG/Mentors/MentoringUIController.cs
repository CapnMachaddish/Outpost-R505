using Content.Shared._WG.Mentors;
using JetBrains.Annotations;
using Robust.Client.UserInterface.Controllers;

namespace Content.Client._WG.Mentors;

/// <summary>
/// Opens the Mentoring page from the Esc menu and its application form, and keeps them in step with the server. The
/// form is kept for the session, so typed answers survive closing it.
/// </summary>
[UsedImplicitly]
public sealed class MentoringUIController : UIController, IOnSystemChanged<WGClientMentorPageSystem>,
    IOnSystemChanged<WGClientMentorSystem>
{
    private WGClientMentorPageSystem? _system;
    private MentoringWindow? _window;
    private MentorApplicationWindow? _form;

    /// <summary>The last page state, for a form opened after it came.</summary>
    private WGMentorPageStateEvent? _state;

    public void OnSystemLoaded(WGClientMentorPageSystem system)
    {
        _system = system;
        system.PageReceived += OnPage;
    }

    public void OnSystemUnloaded(WGClientMentorPageSystem system)
    {
        system.PageReceived -= OnPage;
        _system = null;
        _window?.Close();

        // A new connection starts with an empty form.
        _form?.Close();
        _form = null;
        _state = null;
    }

    public void OnSystemLoaded(WGClientMentorSystem system)
    {
        system.StatusChanged += OnStatusChanged;
    }

    public void OnSystemUnloaded(WGClientMentorSystem system)
    {
        system.StatusChanged -= OnStatusChanged;
    }

    public void ToggleWindow()
    {
        if (_window != null)
        {
            _window.Close();
            return;
        }

        if (_system == null)
            return;

        _window = new MentoringWindow();
        _window.OnClose += () =>
        {
            _window = null;
            _form?.Close();
        };
        _window.ApplyFormPressed += OpenForm;
        _window.ActionPressed += action => _system?.PageAction(action);
        _window.StaffActionPressed += (action, tier) => _system?.PageAction(action, tier);
        _window.OpenCentered();
        _system.RequestPage();
    }

    private void OpenForm()
    {
        if (_form == null)
        {
            _form = new MentorApplicationWindow();
            _form.SubmitPressed += (answers, agreed) => _system?.Apply(answers, agreed);
        }

        if (_state != null)
            _form.SetBlocked(Blocked(_state));

        if (_form.IsOpen)
            _form.MoveToFront();
        else
            _form.OpenCentered();
    }

    /// <summary>Granted, suspended or restored while the page is open: show the new state.</summary>
    private void OnStatusChanged()
    {
        if (_window != null)
            _system?.RequestPage();
    }

    private void OnPage(WGMentorPageStateEvent state)
    {
        _state = state;
        _window?.SetState(state);
        if (_form == null)
            return;

        switch (state.Status)
        {
            case MentorPageStatus.Apply:
                _form.SetBlocked(Blocked(state));
                break;

            // Mentors switched off: nothing to send, but keep what was typed.
            case MentorPageStatus.Disabled:
                _form.Close();
                break;

            // The application went in, or they're on the roster another way: the answers have done their job.
            default:
                _form.Close();
                _form.ClearAnswers();
                break;
        }
    }

    /// <summary>Whether the form can't be sent now; Staff may send it past the requirements to test.</summary>
    private static bool Blocked(WGMentorPageStateEvent state)
    {
        return state.Status != MentorPageStatus.Apply || state.Blocks.Count > 0 && !state.StaffBypass;
    }
}
