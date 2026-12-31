using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.CustomMarkings;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

// The frames of an animated marking: a strip to pick and move them, what can be done to them, and how long each shows.
public sealed partial class CharacterStudioWindow
{
    /// <summary>Tall enough for a frame's preview, its time and a scroll bar under them.</summary>
    private const float FrameStripHeight = CustomMarkingRules.FrameSize * CustomMarkingFrameStrip.PreviewScale + 44;

    private Control _frames = default!;
    private Label _frameLabel = default!;
    private CustomMarkingFrameStrip _frameStrip = default!;
    private CustomMarkingIconButton _addFrame = default!;
    private CustomMarkingIconButton _removeFrame = default!;
    private CustomMarkingIconButton _playButton = default!;
    private CustomMarkingIconButton _reverseFrames = default!;
    private CustomMarkingIconButton _pingPongButton = default!;
    private CustomMarkingIconButton _timeAllButton = default!;
    private CheckBox _onionSkin = default!;
    private FloatSpinBox _frameTime = default!;
    private Control _frameTimeRow = default!;

    private bool _playing;

    /// <summary>Where playing is in <see cref="CustomMarkingArt.PlayOrder"/>.</summary>
    private int _playStep;

    /// <summary>How long the frame shown has been up while playing, in seconds.</summary>
    private float _playTime;

    /// <summary>Most frames the server lets a marking be saved with.</summary>
    private int MaxFrames => Math.Clamp(_cfg.GetCVar(CustomMarkingCVars.MaxFrames), 1, CustomMarkingRules.MaxFrames);

    /// <summary>
    /// Whether a marking is picked whose frames are shown. A server that only allows still markings shows those of one made
    /// before, to take them out.
    /// </summary>
    private bool HasMarkingFrames => PickedMarking?.Art is { } art && (MaxFrames > 1 || art.Frames > 1);

    private void InitializeFrames()
    {
        _frameLabel = new Label
        {
            VerticalAlignment = VAlignment.Center,
            StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel },
        };
        _frameStrip = new CustomMarkingFrameStrip
        {
            SetUpPreview = SetUpPreview,
            ToolTip = Loc.GetString("wg-custom-marking-editor-frame-strip"),
        };
        _frameStrip.FramePicked += SetFrame;
        _frameStrip.DragStarted += StopPlaying;
        _frameStrip.FrameMoved += (from, to) =>
        {
            // With each move, as undoing on the way ends the stroke.
            _stroking = true;
            Art.MoveFrame(from, to);
            ShowFrame(to);
            UpdateFrames();
        };
        _frameStrip.DragEnded += EndStroke;

        _playButton = new CustomMarkingIconButton("play", Loc.GetString("wg-custom-marking-editor-frame-play"), IconScale) { ToggleMode = true };
        _playButton.AddStyleClass(StyleWolfgate.StyleClassCreatorToggle);
        _playButton.OnToggled += args => SetPlaying(args.Pressed);
        _addFrame = Command("add", "wg-custom-marking-editor-frame-add", AddFrame);
        _removeFrame = Command("remove", "wg-custom-marking-editor-frame-remove", RemoveFrame);
        _reverseFrames = Command("reverse", "wg-custom-marking-editor-frame-reverse", () =>
        {
            Change(edited => edited.ReverseFrames());
            SetFrame(Art.Frames - 1 - _frame);
        });
        _timeAllButton = Command("timeall", "wg-custom-marking-editor-frame-time-all",
            () => Change(edited => edited.SetAllFrameTimes(edited.GetFrameTime(_frame))));
        _pingPongButton = new CustomMarkingIconButton("pingpong", Loc.GetString("wg-custom-marking-editor-frame-ping-pong"), IconScale) { ToggleMode = true };
        _pingPongButton.AddStyleClass(StyleWolfgate.StyleClassCreatorToggle);
        _pingPongButton.OnToggled += args =>
        {
            // The play order changes under a running playback.
            StopPlaying();
            Change(edited => edited.PingPong = args.Pressed);
        };
        _onionSkin = Check("wg-custom-marking-editor-onion-skin", "wg-custom-marking-editor-onion-skin-tooltip", false,
            on => _canvas.OnionSkin = on);
        _frameTime = new FloatSpinBox(0.01f, 2)
        {
            Name = "FrameTime",
            HorizontalExpand = true,
            IsValid = seconds => seconds * 1000 >= CustomMarkingRules.MinFrameTime && seconds * 1000 <= CustomMarkingRules.MaxFrameTime,
        };
        _frameTime.OnValueChanged += args => SetFrameTime(args.Value);
        _frameTimeRow = Row(FieldLabel("wg-custom-marking-editor-frame-time"), _frameTime);
        _frameTimeRow.ToolTip = Loc.GetString("wg-custom-marking-editor-frame-time-tooltip",
            ("min", CustomMarkingFrameStrip.Seconds(CustomMarkingRules.MinFrameTime)),
            ("max", CustomMarkingFrameStrip.Seconds(CustomMarkingRules.MaxFrameTime)));

        var heading = Heading("wg-custom-marking-editor-frames");
        heading.HorizontalExpand = true;
        _frames = Column(
            Row(heading, _frameLabel),
            new ScrollContainer
            {
                HScrollEnabled = true,
                VScrollEnabled = false,
                HorizontalExpand = true,
                MinHeight = FrameStripHeight,
                Children = { _frameStrip },
            },
            Row(_playButton, _addFrame, _removeFrame, _timeAllButton, _onionSkin),
            _frameTimeRow);
    }

    private void UpdateFrames()
    {
        _frames.Visible = HasMarkingFrames;

        // Undoing can take away the frame that was shown.
        var frames = Art.Frames;
        if (_frame >= frames)
            ShowFrame(frames - 1);

        var animated = frames > 1;
        if (!animated)
            StopPlaying();

        var single = animated ? null : Loc.GetString("wg-custom-marking-editor-frame-needs-two");
        _frameLabel.Text = Loc.GetString("wg-custom-marking-editor-frame-count", ("frame", _frame + 1), ("frames", frames));
        Allow(_removeFrame, Loc.GetString("wg-custom-marking-editor-frame-remove"), single);
        Allow(_playButton, Loc.GetString("wg-custom-marking-editor-frame-play"), single);
        Allow(_reverseFrames, Loc.GetString("wg-custom-marking-editor-frame-reverse"), single);
        Allow(_timeAllButton, Loc.GetString("wg-custom-marking-editor-frame-time-all"), single);
        Allow(_addFrame, Loc.GetString("wg-custom-marking-editor-frame-add"),
            frames >= MaxFrames ? Loc.GetString("wg-custom-marking-editor-frame-max", ("max", MaxFrames)) : null);
        _pingPongButton.Disabled = frames < 3;
        _pingPongButton.Pressed = Art.PingPong;
        _onionSkin.Disabled = !animated;
        _frameTimeRow.Visible = animated;
        _frameStrip.Refresh(Art, Facing, _frame);
        _frameTime.Value = Art.GetFrameTime(_frame) / 1000f;
        FillFrameRow();
    }

    /// <summary>Shows a frame on the canvas, without touching whether the frames are playing.</summary>
    private void ShowFrame(int frame)
    {
        frame = Math.Clamp(frame, 0, Art.Frames - 1);
        if (frame != _frame)
            _lineEnd = null;

        _frame = frame;
        _canvas.ArtFrame = _frame;
    }

    /// <summary>Goes to a frame to draw on it, round from the last to the first and back.</summary>
    private void SetFrame(int frame)
    {
        StopPlaying();
        var frames = Art.Frames;
        ShowFrame((frame % frames + frames) % frames);
        UpdateFrames();
    }

    /// <summary>Adds a frame after the one shown, as a copy of it, and goes to it.</summary>
    private void AddFrame()
    {
        StopPlaying();
        var added = -1;
        Change(art => added = art.AddFrame(_frame, MaxFrames));
        if (added >= 0)
            SetFrame(added);
    }

    private void RemoveFrame()
    {
        StopPlaying();
        Change(art => art.RemoveFrame(_frame));
    }

    private void SetFrameTime(float seconds)
    {
        var time = (int) MathF.Round(seconds * 1000);
        Change(art => art.SetFrameTime(_frame, time));
    }

    private void SetPlaying(bool playing)
    {
        _playing = playing;
        _playTime = 0;
        _playStep = Math.Max(0, Array.IndexOf(Art.PlayOrder(), _frame));
        _playButton.Pressed = _framePlay.Pressed = _playing;
    }

    private void StopPlaying()
    {
        if (_playing)
            SetPlaying(false);
    }

    private void Play(float seconds)
    {
        if (!_playing)
            return;

        // At most one lap a frame: after a hitch the frames skip ahead rather than spin here.
        var order = Art.PlayOrder();
        _playStep %= order.Length;
        _playTime += seconds;
        for (var i = 0; i < order.Length; i++)
        {
            var shown = Art.GetFrameTime(_frame) / 1000f;
            if (_playTime < shown)
                break;

            _playTime -= shown;
            _playStep = (_playStep + 1) % order.Length;
            ShowFrame(order[_playStep]);
            UpdateFrames();
        }
    }
}
