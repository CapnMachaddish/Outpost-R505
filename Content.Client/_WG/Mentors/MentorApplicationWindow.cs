using System.Linq;
using System.Numerics;
using Content.Shared._WG.Mentors;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Mentors;

/// <summary>
/// The Mentor application form, opened from the Mentoring page: the questions with a count of what's left, the Code
/// of Conduct box and Submit. The controller keeps one for the session, so answers survive closing it.
/// </summary>
public sealed class MentorApplicationWindow : DefaultWindow
{
    public event Action<Dictionary<string, string>, bool>? SubmitPressed;

    private readonly Dictionary<string, TextEdit> _answers = new();
    private readonly Dictionary<string, Label> _counters = new();
    private readonly CheckBox _agree = new();
    private readonly Button _submit = new();

    /// <summary>Whether something stops an application now, so Submit stays off.</summary>
    private bool _blocked = true;

    /// <summary>Set by a press of Submit until the server answers, so a second press sends nothing.</summary>
    private bool _sent;

    public MentorApplicationWindow()
    {
        Title = Loc.GetString("wg-mentor-form-title");
        MinSize = new Vector2(420, 360);
        SetSize = new Vector2(520, 600);

        var form = MentorUi.Column(4);
        form.Margin = new Thickness(8, 4, 8, 8);
        form.AddChild(MentorUi.Text(Loc.GetString("wg-mentor-form-intro")));

        // A box per question with a count of what's left, the optional one said so.
        foreach (var id in MentorForm.Questions)
        {
            var text = Loc.GetString($"wg-mentor-form-{id}");
            if (!MentorForm.Required.Contains(id))
                text = Loc.GetString("wg-mentor-page-optional", ("question", text));

            var question = MentorUi.Text(text, Color.Gray);
            question.Margin = new Thickness(0, 4, 0, 0);
            form.AddChild(question);

            var answer = new TextEdit { HorizontalExpand = true, MinHeight = 56 };
            answer.OnTextChanged += _ => UpdateSubmit();
            _answers[id] = answer;
            form.AddChild(answer);

            var counter = new Label { StyleClasses = { "LabelSubText" }, HorizontalAlignment = HAlignment.Right };
            _counters[id] = counter;
            form.AddChild(counter);
        }

        _agree.Text = Loc.GetString("wg-mentor-page-agree");
        _agree.Margin = new Thickness(0, 6, 0, 0);
        _agree.OnToggled += _ => UpdateSubmit();
        form.AddChild(_agree);

        _submit.Text = Loc.GetString("wg-mentor-form-submit");
        _submit.StyleClasses.Add("OpenBoth");
        _submit.HorizontalAlignment = HAlignment.Left;
        _submit.OnPressed += _ =>
        {
            _sent = true;
            UpdateSubmit();
            SubmitPressed?.Invoke(_answers.ToDictionary(a => a.Key, a => Rope.Collapse(a.Value.TextRope)), _agree.Pressed);
        };
        form.AddChild(_submit);

        Contents.AddChild(MentorUi.Scroll(form));
        UpdateSubmit();
    }

    /// <summary>Takes the page's word on whether anything blocks an application; an answer from the server frees Submit.</summary>
    public void SetBlocked(bool blocked)
    {
        _blocked = blocked;
        _sent = false;
        UpdateSubmit();
    }

    /// <summary>Empties the form, once the application has gone in.</summary>
    public void ClearAnswers()
    {
        foreach (var box in _answers.Values)
        {
            box.TextRope = Rope.Leaf.Empty;
        }

        _agree.Pressed = false;
        _sent = false;
        UpdateSubmit();
    }

    /// <summary>Submit needs the box ticked, the required answers, nothing too long, nothing blocking, and no press waiting.</summary>
    private void UpdateSubmit()
    {
        var missing = false;
        var tooLong = false;
        foreach (var (id, box) in _answers)
        {
            var length = box.TextLength;
            _counters[id].Text = Loc.GetString("wg-mentor-page-counter", ("length", length), ("max", MentorForm.MaxAnswerLength));
            _counters[id].FontColorOverride = length > MentorForm.MaxAnswerLength ? MentorUi.Warm : null;
            tooLong |= length > MentorForm.MaxAnswerLength;
            missing |= MentorForm.Required.Contains(id) && Rope.Collapse(box.TextRope).Trim().Length == 0;
        }

        _submit.Disabled = _blocked || _sent || missing || tooLong || !_agree.Pressed;
        _submit.ToolTip = _blocked ? Loc.GetString("wg-mentor-page-apply-blocked")
            : missing ? Loc.GetString("wg-mentor-page-apply-answers")
            : tooLong ? Loc.GetString("wg-mentor-page-apply-too-long", ("max", MentorForm.MaxAnswerLength))
            : !_agree.Pressed ? Loc.GetString("wg-mentor-page-apply-agree-first")
            : null;
    }
}
