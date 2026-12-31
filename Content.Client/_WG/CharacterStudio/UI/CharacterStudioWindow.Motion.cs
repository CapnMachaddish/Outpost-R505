using System.Linq;
using Content.Client._WG.CustomMarkings;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.BodyRig;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

// The body's animations, the walk, the run, the talk and the poses and loops its player makes: which is worked on, its frames, and
// the body as it is in the one picked, whose parts are arranged and drawn on like the standing body's.
public sealed partial class CharacterStudioWindow
{
    private const float GhostAlpha = 0.35f;

    private readonly List<Button> _poseButtons = new();

    private Control _posePanel = default!;
    private Control _poseControls = default!;
    private Control _poseSettings = default!;
    private OptionButton _motionPick = default!;
    private OptionButton _posePlay = default!;
    private LineEdit _poseName = default!;
    private CheckBox _poseStays = default!;
    private Control _poseFromRow = default!;
    private OptionButton _poseFrom = default!;
    private Control _strideRow = default!;
    private FloatSpinBox _stride = default!;
    private Control _poseWalkRow = default!;
    private Button _poseWalk = default!;
    private CustomMarkingIconButton _dropWalk = default!;
    private OptionButton _loopWhen = default!;
    private Control _poseEnd = default!;
    private Control _loopRow = default!;
    private Control _loopWait = default!;
    private FloatSpinBox _shortestWait = default!;
    private FloatSpinBox _longestWait = default!;
    private Control _loopFollow = default!;
    private OptionButton _loopLeader = default!;
    private Button _newPose = default!;
    private Button _newLoop = default!;
    private CustomMarkingIconButton _dropPose = default!;
    private WrapContainer _poseRow = default!;
    private Button _makeMotion = default!;
    private CustomMarkingIconButton _playMotion = default!;
    private CustomMarkingIconButton _addPose = default!;
    private CustomMarkingIconButton _removePose = default!;
    private CustomMarkingIconButton _poseEarlier = default!;
    private CustomMarkingIconButton _poseLater = default!;
    private CustomMarkingIconButton _poseTimeAll = default!;
    private CheckBox _ghostBox = default!;
    private FloatSpinBox _poseTime = default!;
    private Control _poseTimeRow = default!;
    private Button _resetPose = default!;

    /// <summary>The ids of the loops in the list of animations start here; the walk is 0, and the poses follow it.</summary>
    private const int FirstLoop = 100;

    /// <summary>The id of the talk in the list of animations, which no pose reaches.</summary>
    private const int TalkItem = FirstLoop - 1;

    /// <summary>The id of the run in the list of animations, which no pose reaches either.</summary>
    private const int RunItem = FirstLoop - 2;

    /// <summary>The ids of the poses' walks in the list of animations start here, past every loop, and those of their runs past them.</summary>
    private const int FirstPoseWalk = FirstLoop * 2;

    private const int FirstPoseRun = FirstLoop * 3;

    /// <summary>Milliseconds in a step of the fields for a loop's waits, a tenth of a second.</summary>
    private const int WaitStep = 100;

    /// <summary>The animation worked on: a walk, or a pose or a loop, by its number (<see cref="BodyRigData.Animation"/>).</summary>
    private (BodyRigTrigger Trigger, int Number) _motion = (BodyRigTrigger.Walk, 0);

    /// <summary>The frame picked, or -1 for the standing body.</summary>
    private int _pose = -1;

    private bool _playingMotion;

    /// <summary>The body in the frame it was last put in, kept while neither changes.</summary>
    private (BodyRigData Body, BodyRigFrame Frame, BodyRigData Posed)? _posed;

    /// <summary>The frame before the one picked, drawn faintly over the body.</summary>
    private OwnedTexture? _ghost;

    private List<BodyRigFrame>? MotionFrames => _doc.Body is { } body ? FramesOf(body) : null;

    /// <summary>The pose whose walk is worked on, or -1 while that is something else.</summary>
    private int WalkedPose => _motion.Trigger == BodyRigTrigger.Walk ? BodyRigData.PoseOf(_motion.Number) : -1;

    /// <summary>The pose or the loop worked on, or null while that is a walk or the talk.</summary>
    private BodyRigAnimation? PickedPose =>
        BodyRigRules.IsNamed(_motion.Trigger) ? _doc.Body?.Animation(_motion.Trigger, _motion.Number) : null;

    private BodyRigAnimation? PickedLoop => PickedPose is { Trigger: BodyRigTrigger.Loop } loop ? loop : null;

    /// <summary>Whether the part picked isn't one that the loop whose frame is worked on plays on.</summary>
    private bool OffLoop =>
        PickedPart != null && PoseFrame != null && PickedLoop is { } loop && !BodyRigLoops.IsUnder(_doc.Body!, _pick.Id, loop.Part);

    private List<BodyRigFrame>? FramesOf(BodyRigData body)
    {
        return body.Frames(_motion.Trigger, _motion.Number);
    }

    /// <summary>The frame of the body worked on, or null while that is the standing body or something else.</summary>
    private BodyRigFrame? PoseFrame =>
        PickedMarking == null && _pose >= 0 && MotionFrames is { } frames && _pose < frames.Count ? frames[_pose] : null;

    /// <summary>The body as the canvas shows it: in the frame picked, or as it stands.</summary>
    private BodyRigData? ShownBody
    {
        get
        {
            if (_doc.Body is not { } body || PoseFrame is not { } frame)
                return _doc.Body;

            if (_posed is not { } known || !ReferenceEquals(known.Body, body) || !ReferenceEquals(known.Frame, frame))
                _posed = known = (body, frame, BodyRigPose.Apply(body, frame));

            return known.Posed;
        }
    }

    /// <summary>Most frames the server lets an animation have.</summary>
    private int MaxPoseFrames => _bodies.Limits.Caps.Frames;

    /// <summary>Most poses the server lets a body have.</summary>
    private int MaxPoses => MaxPoseFrames > 0 ? _bodies.Limits.Caps.Poses : 0;

    /// <summary>Most loops the server lets a body have.</summary>
    private int MaxLoops => MaxPoseFrames > 0 ? _bodies.Limits.Caps.Loops : 0;

    private Control BuildPosePanel()
    {
        _motionPick = new OptionButton { HorizontalExpand = true, ToolTip = Loc.GetString("wg-character-studio-motion-pick-tooltip") };
        _motionPick.OnItemSelected += args =>
        {
            if (args.Id >= FirstPoseRun)
                PickMotion(BodyRigTrigger.Walk, BodyRigData.WalkOf(args.Id - FirstPoseRun, BodyRigGait.Run));
            else if (args.Id >= FirstPoseWalk)
                PickMotion(BodyRigTrigger.Walk, BodyRigData.WalkOf(args.Id - FirstPoseWalk));
            else if (args.Id >= FirstLoop)
                PickMotion(BodyRigTrigger.Loop, args.Id - FirstLoop);
            else if (args.Id == TalkItem)
                PickMotion(BodyRigTrigger.Talk, 0);
            else if (args.Id == RunItem)
                PickMotion(BodyRigTrigger.Walk, BodyRigData.WalkOf(-1, BodyRigGait.Run));
            else
                PickMotion(args.Id == 0 ? BodyRigTrigger.Walk : BodyRigTrigger.Pose, Math.Max(0, args.Id - 1));
        };
        _newPose = TextButton("wg-character-studio-pose-new", NewPose);
        _newLoop = TextButton("wg-character-studio-loop-new", NewLoop);
        _newPose.HorizontalExpand = true;
        _newLoop.HorizontalExpand = true;
        _loopWhen = Options<BodyRigWhen>("wg-character-studio-loop-when", when => EditPose(loop => loop.When = when));
        _loopWhen.HorizontalExpand = true;
        _loopWhen.ToolTip = Loc.GetString("wg-character-studio-loop-when-tooltip");
        _loopRow = Row(FieldLabel("wg-character-studio-loop-when"), _loopWhen);
        BuildTiming();
        _poseName = new LineEdit { HorizontalExpand = true, SelectAllOnFocus = true, IsValid = text => text.Length <= BodyRigRules.MaxNameLength };
        _poseName.OnTextEntered += _ => RenamePose();
        _poseName.OnFocusExit += _ => RenamePose();
        _posePlay = Options<BodyRigPlay>("wg-character-studio-pose-play", play =>
        {
            if (PickedPose is { Trigger: BodyRigTrigger.Pose })
                EditBody(body => StudioBody.SetPlay(body, _motion.Number, play));
            else
                EditPose(loop => loop.Play = play);
        });
        _posePlay.HorizontalExpand = true;
        _posePlay.ToolTip = Loc.GetString("wg-character-studio-pose-play-tooltip");
        _poseStays = Check("wg-character-studio-pose-stays", "wg-character-studio-pose-stays-tooltip", false,
            stays => EditPose(pose => pose.Stays = stays));
        _poseFrom = new OptionButton { HorizontalExpand = true, ToolTip = Loc.GetString("wg-character-studio-pose-from-tooltip") };
        _poseFrom.OnItemSelected += args => EditPose(pose => pose.From = args.Id - 1);
        _poseFromRow = Row(FieldLabel("wg-character-studio-pose-from"), _poseFrom);
        BuildStride();
        _poseWalk = TextButton("wg-character-studio-pose-walk-make", PickWalk);
        _poseWalk.HorizontalExpand = true;
        _dropWalk = Command("trash", "wg-character-studio-pose-walk-delete", DropWalk);
        _poseWalkRow = Row(_poseWalk, _dropWalk);
        _dropPose = Command("trash", "wg-character-studio-pose-delete", DropPose);
        _poseSettings = Column(
            Row(FieldLabel("wg-character-studio-pose-name"), _poseName, _dropPose),
            _loopRow,
            _poseFromRow,
            _poseEnd = Row(FieldLabel("wg-character-studio-pose-end"), _posePlay),
            _loopWait,
            _loopFollow,
            _poseStays);
        _poseRow = new WrapContainer { SeparationOverride = 2, CrossSeparationOverride = 2 };
        _makeMotion = TextButton("wg-character-studio-motion-make", AddPose);
        _playMotion = new CustomMarkingIconButton("play", Loc.GetString("wg-character-studio-motion-play"), IconScale) { ToggleMode = true };
        _playMotion.AddStyleClass(StyleWolfgate.StyleClassCreatorToggle);
        _playMotion.OnToggled += args => SetPlayingMotion(args.Pressed);
        _addPose = Command("add", "wg-character-studio-motion-add", AddPose);
        _removePose = Command("remove", "wg-character-studio-motion-remove", RemovePose);
        _poseEarlier = Command("left", "wg-character-studio-motion-earlier", () => MovePose(-1));
        _poseLater = Command("right", "wg-character-studio-motion-later", () => MovePose(1));
        _poseTimeAll = Command("timeall", "wg-character-studio-motion-time-all", () =>
        {
            if (PoseFrame is { } picked)
                EditBody(body => FramesOf(body)!.ForEach(frame => frame.Time = picked.Time));
        });
        _ghostBox = Check("wg-custom-marking-editor-onion-skin", "wg-character-studio-motion-ghost-tooltip", true, _ => UpdateStack());
        _poseTime = new FloatSpinBox(0.01f, 2)
        {
            Name = "PoseTime",
            HorizontalExpand = true,
            IsValid = seconds => MathF.Round(seconds * 1000) is >= BodyRigRules.MinFrameTime and <= BodyRigRules.MaxFrameTime,
        };
        _poseTime.OnValueChanged += args =>
        {
            // The box says so whenever it loses the keyboard, too.
            var time = (int) MathF.Round(args.Value * 1000);
            if (PoseFrame?.Time != time)
                EditFrame((_, frame) => frame.Time = time);
        };
        _resetPose = TextButton("wg-character-studio-motion-reset", () =>
        {
            if (PickedPart != null)
                EditFrame((body, frame) => StudioBody.ResetPart(body, frame, _pick.Id));
        });
        _poseTimeRow = Row(FieldLabel("wg-character-studio-motion-time"), _poseTime, _resetPose);
        var heading = Heading("wg-character-studio-motion");
        heading.HorizontalExpand = true;
        _poseControls = Column(
            _poseRow,
            Row(_playMotion, _addPose, _removePose, _poseEarlier, _poseLater, _poseTimeAll, _ghostBox),
            _poseTimeRow);
        return _posePanel = Column(Row(heading, _makeMotion), Row(_newPose, _newLoop), _motionPick, _poseSettings, _poseWalkRow, _strideRow, _poseControls, _movementButton);
    }

    /// <summary>Makes what sets how far the body goes in a round of the walk worked on.</summary>
    private void BuildStride()
    {
        _stride = new FloatSpinBox(1, 0)
        {
            Name = "Stride",
            HorizontalExpand = true,
            IsValid = pixels => pixels is >= 0 and <= BodyRigRules.MaxStride,
        };
        _stride.OnValueChanged += args =>
        {
            // The box says so whenever it loses the keyboard, too.
            var stride = (int) MathF.Round(args.Value);
            if (PickedWalk is { } walk && walk.Stride != stride)
                EditStride(stride);
        };
        var label = FieldLabel("wg-character-studio-stride");
        label.MouseFilter = MouseFilterMode.Pass;
        // The box's own parts are what is pointed at.
        foreach (var control in _stride.Children.Append(label))
        {
            control.ToolTip = Loc.GetString("wg-character-studio-stride-tooltip", ("max", BodyRigRules.MaxStride));
        }

        var suggest = TextButton("wg-character-studio-stride-suggest", SuggestStride);
        suggest.Name = "SuggestStride";
        suggest.ToolTip = Loc.GetString("wg-character-studio-stride-suggest-tooltip");
        _strideRow = Row(label, _stride, suggest);
    }

    /// <summary>The walk or the run worked on, or null while that is something else or has no frames.</summary>
    private BodyRigAnimation? PickedWalk => _motion.Trigger == BodyRigTrigger.Walk ? _doc.Body?.Animation(_motion.Trigger, _motion.Number) : null;

    private void EditStride(int stride)
    {
        EditBody(body => body.Animation(_motion.Trigger, _motion.Number)!.Stride = stride);
    }

    /// <summary>Gives the walk worked on the stride its feet stand still with.</summary>
    private void SuggestStride()
    {
        if (PickedWalk is not { } walk)
            return;

        if (StudioBody.SuggestStride(_doc.Body!, walk) is { } stride)
            EditStride(stride);
        else
            SetStatus(Loc.GetString("wg-character-studio-stride-none"), true);
    }

    /// <summary>Makes what sets when a loop that starts over plays again: the waits between plays, and the loop it plays with.</summary>
    private void BuildTiming()
    {
        _shortestWait = WaitBox("ShortestWait", loop => loop.ShortestWait, (loop, wait) =>
        {
            loop.ShortestWait = wait;
            loop.LongestWait = Math.Max(wait, loop.LongestWait);
        });
        _longestWait = WaitBox("LongestWait", loop => loop.LongestWait, (loop, wait) =>
        {
            loop.LongestWait = wait;
            loop.ShortestWait = Math.Min(wait, loop.ShortestWait);
        });
        var waits = FieldLabel("wg-character-studio-loop-wait");
        _loopWait = Column(waits, Row(_shortestWait, FieldLabel("wg-character-studio-loop-wait-to"), _longestWait));
        var tip = Loc.GetString("wg-character-studio-loop-wait-tooltip", ("max", BodyRigRules.MaxLoopWait / 1000));
        waits.MouseFilter = MouseFilterMode.Pass;
        // The boxes' own parts are what is pointed at.
        foreach (var control in _shortestWait.Children.Concat(_longestWait.Children).Append(waits))
        {
            control.ToolTip = tip;
        }

        _loopLeader = new OptionButton { HorizontalExpand = true, ToolTip = Loc.GetString("wg-character-studio-loop-follow-tooltip") };
        _loopLeader.OnItemSelected += args => EditPose(loop => loop.Follows = args.Id - 1);
        _loopFollow = Row(FieldLabel("wg-character-studio-loop-follow"), _loopLeader);
    }

    /// <summary>A box for one of a loop's waits, in seconds.</summary>
    private FloatSpinBox WaitBox(string name, Func<BodyRigAnimation, int> wait, Action<BodyRigAnimation, int> change)
    {
        var box = new FloatSpinBox(1, 1)
        {
            Name = name,
            HorizontalExpand = true,
            IsValid = seconds => seconds is >= 0 and <= BodyRigRules.MaxLoopWait / 1000f,
        };
        box.OnValueChanged += args =>
        {
            // The box says so whenever it loses the keyboard, too, and shows less than may be stored.
            var steps = (int) MathF.Round(args.Value * 1000 / WaitStep);
            if (PickedLoop is { } loop && WaitSteps(wait(loop)) != steps)
                EditPose(changed => change(changed, steps * WaitStep));
        };
        return box;
    }

    private static int WaitSteps(int wait)
    {
        return (int) MathF.Round((float) wait / WaitStep);
    }

    /// <summary>Fills in when a loop that starts over plays again, and hides what doesn't apply to it.</summary>
    private void FillTiming(BodyRigAnimation pose)
    {
        var repeats = pose.Trigger == BodyRigTrigger.Loop && BodyRigLoops.Repeats(pose);
        _loopWait.Visible = repeats && pose.Follows < 0;
        _shortestWait.Value = WaitSteps(pose.ShortestWait) * WaitStep / 1000f;
        _longestWait.Value = WaitSteps(pose.LongestWait) * WaitStep / 1000f;

        _loopLeader.Clear();
        _loopLeader.AddItem(Loc.GetString("wg-character-studio-loop-follow-none"), 0);
        for (var i = 0; repeats && i < _doc.Body!.Count(BodyRigTrigger.Loop); i++)
        {
            if (i != _motion.Number && BodyRigLoops.CanLead(_doc.Body, i))
                _loopLeader.AddItem(_doc.Body.Animation(BodyRigTrigger.Loop, i)!.Name, i + 1);
        }

        // One that others follow can't follow another.
        _loopFollow.Visible = repeats
                              && _loopLeader.ItemCount > 1
                              && !_doc.Body!.Animations.Exists(loop => loop.Trigger == BodyRigTrigger.Loop && loop.Follows == _motion.Number);
        if (_loopFollow.Visible)
            _loopLeader.SelectId(pose.Follows + 1);
    }

    private void FillPoses()
    {
        var count = MotionFrames?.Count ?? 0;
        var shows = _doc.Body != null && PickedMarking == null && _mode is StudioMode.Draw or StudioMode.Arrange or StudioMode.Anchors;
        _posePanel.Visible = shows && (MaxPoseFrames > 0 || _doc.Body!.Animations.Count > 0);
        // There is nothing to stop it with while the panel is away.
        if (!_posePanel.Visible && _playingMotion)
            SetPlayingMotion(false);

        if (_doc.Body == null)
            ShowMovement(false);

        _makeMotion.Visible = count == 0;
        _poseControls.Visible = count > 0;
        FillPose();
        if (_poseButtons.Count != count + 1)
            MakePoseButtons(count);

        for (var i = 0; i < _poseButtons.Count; i++)
        {
            _poseButtons[i].Pressed = i == _pose + 1;
        }

        _playMotion.Pressed = _playingMotion;
        var picked = PoseFrame;
        var reason = picked == null ? Loc.GetString("wg-character-studio-reason-pose") : null;
        var full = FullReason();
        Allow(_addPose, Loc.GetString("wg-character-studio-motion-add"), full);
        Allow(_makeMotion, Loc.GetString(_motion.Trigger == BodyRigTrigger.Talk
            ? "wg-character-studio-motion-make-talk-tooltip"
            : BodyRigData.GaitOf(_motion.Number) == BodyRigGait.Run && _motion.Trigger == BodyRigTrigger.Walk
                ? "wg-character-studio-motion-make-run-tooltip"
                : WalkedPose >= 0
                    ? "wg-character-studio-pose-walk-make-tooltip"
                    : "wg-character-studio-motion-make-tooltip"), full);
        _strideRow.Visible = PickedWalk != null;
        _stride.Value = PickedWalk?.Stride ?? 0;
        Allow(_removePose, Loc.GetString("wg-character-studio-motion-remove"), reason);
        Allow(_poseEarlier, Loc.GetString("wg-character-studio-motion-earlier"), reason);
        Allow(_poseLater, Loc.GetString("wg-character-studio-motion-later"), reason);
        Allow(_poseTimeAll, Loc.GetString("wg-character-studio-motion-time-all"), reason);
        _poseTimeRow.Visible = picked != null;
        _poseTimeRow.ToolTip = Loc.GetString(
            _motion.Trigger != BodyRigTrigger.Walk
                ? "wg-character-studio-pose-time-tooltip"
                : PickedWalk is { Stride: > 0 }
                    ? "wg-character-studio-stride-time-tooltip"
                    : "wg-character-studio-motion-time-tooltip",
            ("min", CustomMarkingFrameStrip.Seconds(BodyRigRules.MinFrameTime)),
            ("max", CustomMarkingFrameStrip.Seconds(BodyRigRules.MaxFrameTime)));
        _poseTime.Value = (picked?.Time ?? BodyRigFrame.DefaultTime) / 1000f;
        FillCarry();
        Allow(_resetPose, Loc.GetString("wg-character-studio-motion-reset-tooltip"),
            PickedPart == null ? Loc.GetString("wg-character-studio-reason-pick-part") : null);
    }

    /// <summary>Why no frame can be added to the animation worked on, if so.</summary>
    private string? FullReason()
    {
        if ((MotionFrames?.Count ?? 0) >= MaxPoseFrames)
            return Loc.GetString("wg-character-studio-reason-max-frames", ("max", MaxPoseFrames));

        // A new frame is a copy of the one picked, with the art drawn for it; the first of a pose's walk, of the pose's last.
        var copied = PoseFrame ?? (_doc.Body is { } body ? StudioBody.LastFrame(body, WalkedPose) : null);
        return RedrawnReason(copied) ?? FullReason(_motion.Trigger == BodyRigTrigger.Loop);
    }

    /// <summary>Why a frame can't be copied with the art drawn for it, if so.</summary>
    private string? RedrawnReason(BodyRigFrame? copied)
    {
        return copied != null && BodyRigRules.CountRedrawn(copied) is var more and > 0
               && BodyRigRules.CountRedrawn(_doc.Body!) + more > _bodies.Limits.Caps.Redrawn
            ? _bodies.ErrorText("wg-body-rig-error-redrawn")
            : null;
    }

    /// <summary>Why no frame can be added to any loop, or to the walks, the talk and the poses, if so.</summary>
    private string? FullReason(bool loops)
    {
        return _doc.Body is { } body && BodyRigRules.CountFrames(body, loops) >= _bodies.Limits.Caps.Total(loops)
            ? _bodies.ErrorText(loops ? "wg-body-rig-error-total-loop-frames" : "wg-body-rig-error-total-frames")
            : null;
    }

    /// <summary>Why the part picked can't be given a loop, or null when it can.</summary>
    private string? LoopReason()
    {
        if (PickedPart == null)
            return Loc.GetString("wg-character-studio-reason-pick-part");

        if (_doc.Body!.Count(BodyRigTrigger.Loop) >= MaxLoops)
            return Loc.GetString("wg-character-studio-reason-max-loops", ("max", MaxLoops));

        return BodyRigLoops.Fault(_doc.Body, _pick.Id, out _) is { } fault ? _bodies.ErrorText(fault) : FullReason(true);
    }

    /// <summary>Fills in the list of animations, and what is set for the pose worked on.</summary>
    private void FillPose()
    {
        _motionPick.Clear();
        _motionPick.AddItem(Loc.GetString("wg-character-studio-motion-walk"), 0);
        _motionPick.AddItem(Loc.GetString("wg-character-studio-motion-run"), RunItem);
        _motionPick.AddItem(Loc.GetString("wg-character-studio-motion-talk"), TalkItem);
        var number = 0;
        var loops = 0;
        foreach (var animation in _doc.Body?.Animations ?? new List<BodyRigAnimation>())
        {
            if (animation.Trigger == BodyRigTrigger.Pose)
            {
                number++;
                _motionPick.AddItem(Loc.GetString("wg-character-studio-pose-item", ("number", number), ("name", animation.Name)), number);
                if (animation.Stays)
                {
                    _motionPick.AddItem(Loc.GetString("wg-character-studio-pose-walk-item", ("number", number), ("name", animation.Name)),
                        FirstPoseWalk + number - 1);
                    _motionPick.AddItem(Loc.GetString("wg-character-studio-pose-run-item", ("number", number), ("name", animation.Name)),
                        FirstPoseRun + number - 1);
                }
            }
            else if (animation.Trigger == BodyRigTrigger.Loop)
            {
                _motionPick.AddItem(Loc.GetString("wg-character-studio-loop-item", ("name", animation.Name)), FirstLoop + loops++);
            }
        }

        _motionPick.SelectId(_motion.Trigger switch
        {
            BodyRigTrigger.Pose => _motion.Number + 1,
            BodyRigTrigger.Loop => FirstLoop + _motion.Number,
            BodyRigTrigger.Talk => TalkItem,
            _ when BodyRigData.GaitOf(_motion.Number) == BodyRigGait.Run => WalkedPose >= 0 ? FirstPoseRun + WalkedPose : RunItem,
            _ => WalkedPose >= 0 ? FirstPoseWalk + WalkedPose : 0,
        });
        _newPose.Visible = MaxPoses > 0;
        Allow(_newPose, Loc.GetString("wg-character-studio-pose-new-tooltip"),
            number >= MaxPoses ? Loc.GetString("wg-character-studio-reason-max-poses", ("max", MaxPoses)) : FullReason(false));
        _newLoop.Visible = MaxLoops > 0;
        Allow(_newLoop, Loc.GetString("wg-character-studio-loop-new-tooltip"), LoopReason());

        var pose = PickedPose;
        FillWalk(pose);
        _poseSettings.Visible = pose != null;
        if (pose == null)
            return;

        var loop = pose.Trigger == BodyRigTrigger.Loop;
        _loopRow.Visible = loop;
        FillTiming(pose);
        _poseStays.Visible = !loop;
        _poseFromRow.Visible = !loop;
        if (!loop)
            FillFrom(pose);

        // One that always plays has nothing to end at.
        _poseEnd.Visible = !loop || pose.When != BodyRigWhen.Always;
        _loopWhen.SelectId((byte) pose.When);
        _poseName.ToolTip = Loc.GetString(loop ? "wg-character-studio-loop-name-tooltip" : "wg-character-studio-pose-name-tooltip");
        _dropPose.ToolTip = Loc.GetString(loop
            ? "wg-character-studio-loop-delete"
            : HasWalk(_motion.Number)
                ? "wg-character-studio-pose-delete-with-walk"
                : "wg-character-studio-pose-delete");

        _poseName.Text = pose.Name;
        _posePlay.SelectId((byte) pose.Play);
        _poseStays.Pressed = pose.Stays;
        Allow(_poseStays, Loc.GetString("wg-character-studio-pose-stays-tooltip"),
            !loop && HasWalk(_motion.Number) ? Loc.GetString("wg-character-studio-reason-pose-walk") : null);
    }

    /// <summary>Fills in the poses that one can be struck from.</summary>
    private void FillFrom(BodyRigAnimation pose)
    {
        _poseFrom.Clear();
        _poseFrom.AddItem(Loc.GetString("wg-character-studio-motion-standing"), 0);
        for (var i = 0; i < _doc.Body!.Count(BodyRigTrigger.Pose); i++)
        {
            if (StudioBody.CanStartFrom(_doc.Body, _motion.Number, i))
                _poseFrom.AddItem(Loc.GetString("wg-character-studio-pose-item", ("number", i + 1), ("name", _doc.Body.Animation(BodyRigTrigger.Pose, i)!.Name)), i + 1);
        }

        // A draft may have one that can't be.
        _poseFrom.TrySelectId(pose.From + 1);
    }

    /// <summary>Whether a pose has a walk or a run.</summary>
    private bool HasWalk(int pose)
    {
        return _doc.Body?.WalkFor(pose, BodyRigGait.Walk) != null;
    }

    /// <summary>Fills in what leads from a kept pose to its walk and back.</summary>
    private void FillWalk(BodyRigAnimation? pose)
    {
        _poseWalkRow.Visible = WalkedPose >= 0 || pose is { Trigger: BodyRigTrigger.Pose, Stays: true };
        if (!_poseWalkRow.Visible)
            return;

        var made = WalkedPose >= 0 ? PickedWalk != null : HasWalk(_motion.Number);
        var key = WalkedPose >= 0 ? "back" : made ? "edit" : "make";
        _poseWalk.Text = Loc.GetString($"wg-character-studio-pose-walk-{key}");
        Allow(_poseWalk, Loc.GetString($"wg-character-studio-pose-walk-{key}-tooltip"), key == "make" ? WalkReason() : null);
        _dropWalk.Visible = made;
        var runs = WalkedPose >= 0 ? BodyRigData.GaitOf(_motion.Number) == BodyRigGait.Run : made && _doc.Body!.Animation(BodyRigTrigger.Walk, BodyRigData.WalkOf(_motion.Number, BodyRigGait.Run)) != null;
        _dropWalk.ToolTip = Loc.GetString(!runs
            ? "wg-character-studio-pose-walk-delete"
            : WalkedPose >= 0
                ? "wg-character-studio-pose-run-delete"
                : "wg-character-studio-pose-walks-delete");
    }

    /// <summary>Why the pose worked on can't be given a walk, if so.</summary>
    private string? WalkReason()
    {
        if (MaxPoseFrames == 0)
            return _bodies.ErrorText("wg-body-rig-error-frames-off");

        return RedrawnReason(StudioBody.LastFrame(_doc.Body!, _motion.Number)) ?? FullReason(false);
    }

    /// <summary>Makes a button for the standing body and one for each frame.</summary>
    private void MakePoseButtons(int count)
    {
        _poseRow.RemoveAllChildren();
        _poseButtons.Clear();
        var group = new ButtonGroup();
        for (var i = -1; i < count; i++)
        {
            var pose = i;
            var button = new Button
            {
                Text = i < 0 ? Loc.GetString("wg-character-studio-motion-standing") : (i + 1).ToString(),
                ToolTip = Loc.GetString(i < 0 ? "wg-character-studio-motion-standing-tooltip" : "wg-character-studio-motion-frame-tooltip"),
                ToggleMode = true,
                Group = group,
                StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
            };
            button.OnPressed += _ => PickPose(pose);
            _poseButtons.Add(button);
            _poseRow.AddChild(button);
        }
    }

    /// <summary>Picks an animation to work on, and its first frame if it has any.</summary>
    public void PickMotion(BodyRigTrigger trigger, int number)
    {
        EndStroke();
        // Between poses the dolls go from the one to the other.
        var plays = _playingMotion && _motion.Trigger == BodyRigTrigger.Pose && trigger == BodyRigTrigger.Pose;
        _motion = (trigger, number);
        PickPose(0, plays);
        if (OffLoop)
            Pick(StudioPick.Part(PickedLoop!.Part));
    }

    /// <summary>Adds a pose for the player to name, and picks it.</summary>
    private void NewPose()
    {
        if (_doc.Body?.Count(BodyRigTrigger.Pose) >= MaxPoses || FullReason(false) != null)
            return;

        EditBody(body =>
        {
            _motion = (BodyRigTrigger.Pose, StudioBody.AddPose(body, number => Loc.GetString("wg-character-studio-pose-default", ("number", number))));
            _pose = 0;
        });
        _poseName.GrabKeyboardFocus();
    }

    /// <summary>Goes from a kept pose to its walk, making the first frame of one that has none, or back from there.</summary>
    private void PickWalk()
    {
        if (WalkedPose >= 0)
        {
            PickMotion(BodyRigTrigger.Pose, WalkedPose);
            return;
        }

        if (PickedPose is not { Trigger: BodyRigTrigger.Pose, Stays: true })
            return;

        if (_doc.Body!.WalkFor(_motion.Number, BodyRigGait.Walk) is { } made)
        {
            PickMotion(BodyRigTrigger.Walk, made);
            return;
        }

        if (WalkReason() != null)
            return;

        var number = BodyRigData.WalkOf(_motion.Number);
        EditBody(body =>
        {
            _motion = (BodyRigTrigger.Walk, number);
            _pose = StudioBody.AddFrame(body, BodyRigTrigger.Walk, -1, number);
        });
    }

    /// <summary>Takes the walk worked on away, or both of the pose that is, and goes back to the pose.</summary>
    private void DropWalk()
    {
        var pose = WalkedPose >= 0 ? WalkedPose : _motion.Number;
        if (WalkedPose < 0 && _motion.Trigger != BodyRigTrigger.Pose || !HasWalk(pose))
            return;

        EditBody(body =>
        {
            StudioBody.RemoveWalk(body, pose, WalkedPose >= 0 ? BodyRigData.GaitOf(_motion.Number) : null);
            if (_motion.Trigger == BodyRigTrigger.Pose)
                return;

            _motion = (BodyRigTrigger.Pose, pose);
            _pose = 0;
        });
    }

    /// <summary>Adds a loop to the part picked, and picks it.</summary>
    private void NewLoop()
    {
        if (LoopReason() != null)
            return;

        EditBody(body =>
        {
            _motion = (BodyRigTrigger.Loop, StudioBody.AddLoop(body, _pick.Id, PartName(_pick.Id)));
            _pose = 0;
        });
        _poseName.GrabKeyboardFocus();
    }

    /// <summary>Gives the pose or the loop worked on the name entered, unless it is none or another's.</summary>
    private void RenamePose()
    {
        if (PickedPose is not { } pose)
            return;

        var name = BodyRigRules.CleanName(_poseName.Text);
        var taken = _doc.Body!.Animations.Exists(other => other != pose && string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase));
        if (name.Length == 0 || taken || name == pose.Name)
            _poseName.Text = pose.Name;
        else
            EditPose(renamed => renamed.Name = name);
    }

    /// <summary>Takes the pose, with its walk, or the loop worked on away.</summary>
    private void DropPose()
    {
        if (PickedPose == null)
            return;

        EditBody(body =>
        {
            var dropped = body.Animation(_motion.Trigger, _motion.Number);
            body.RemoveAnimations(animation => animation == dropped);
        });
    }

    /// <summary>Runs an edit of the pose or the loop worked on.</summary>
    private void EditPose(Action<BodyRigAnimation> edit)
    {
        if (PickedPose != null)
            EditBody(body => edit(body.Animation(_motion.Trigger, _motion.Number)!));
    }

    /// <summary>Picks a frame of the animation to work on, or the standing body for -1.</summary>
    public void PickPose(int pose)
    {
        PickPose(pose, false);
    }

    private void PickPose(int pose, bool plays)
    {
        EndStroke();
        _playingMotion = plays;
        _pose = Math.Clamp(pose, -1, (MotionFrames?.Count ?? 0) - 1);
        LoadSketch();
        Changed(false);
    }

    /// <summary>Goes back to the standing body, which is what most settings are about: a frame doesn't offer them.</summary>
    private void LeaveFrame()
    {
        if (_pose >= 0)
            PickPose(-1);
    }

    /// <summary>Goes a frame on or back, round from the last to the first.</summary>
    private void StepPose(int by)
    {
        var count = MotionFrames?.Count ?? 0;
        if (count > 0)
            PickPose(_pose >= 0 ? (_pose + by + count) % count : by > 0 ? 0 : count - 1);
    }

    /// <summary>Runs an edit of the frame picked.</summary>
    private void EditFrame(Action<BodyRigData, BodyRigFrame> edit)
    {
        if (PoseFrame != null)
            EditBody(body => edit(body, FramesOf(body)![_pose]));
    }

    /// <summary>Adds a frame after the one picked, as a copy of it, and picks it.</summary>
    private void AddPose()
    {
        if (FullReason() == null)
            EditBody(body => _pose = StudioBody.AddFrame(body, _motion.Trigger, _pose, _motion.Number));
    }

    private void RemovePose()
    {
        if (PoseFrame == null)
            return;

        EditBody(body =>
        {
            var last = FramesOf(body)!.Count == 1;
            StudioBody.RemoveFrame(body, _motion.Trigger, _pose, _motion.Number);
            _pose = last ? -1 : Math.Min(_pose, FramesOf(body)!.Count - 1);
        });
    }

    /// <summary>Moves the frame picked along the animation, as far as it goes.</summary>
    private void MovePose(int by)
    {
        if (PoseFrame == null || MotionFrames is not { } frames || _pose + by < 0 || _pose + by >= frames.Count)
            return;

        EditBody(body =>
        {
            var moved = FramesOf(body)!;
            (moved[_pose], moved[_pose + by]) = (moved[_pose + by], moved[_pose]);
            _pose += by;
        });
    }

    /// <summary>Has the dolls play the animation worked on, a pose the way in and out over and over, or stop.</summary>
    private void SetPlayingMotion(bool playing)
    {
        _playingMotion = playing;
        _playMotion.Pressed = playing;
        ShowPoses();
    }

    /// <summary>Keeps the animation and the frame picked among those there are.</summary>
    private void CheckPose()
    {
        if (BodyRigRules.IsNamed(_motion.Trigger))
        {
            var others = _doc.Body?.Count(_motion.Trigger) ?? 0;
            if (_motion.Number >= others)
            {
                _motion = others > 0 ? (_motion.Trigger, others - 1) : (BodyRigTrigger.Walk, 0);
                _pose = -1;
            }
        }

        if (WalkedPose >= 0 && _doc.Body?.Animation(BodyRigTrigger.Pose, WalkedPose) is not { Stays: true })
        {
            _motion = (BodyRigTrigger.Walk, 0);
            _pose = -1;
        }

        var count = MotionFrames?.Count ?? 0;
        _pose = Math.Min(_pose, count - 1);
        _playingMotion &= count > 0;
    }

    /// <summary>Puts the dolls in the frame picked, or lets them play, their loops while they stand too. The canvas' own never plays.</summary>
    private void ShowPoses()
    {
        foreach (var doll in _dolls.Concat(_outfitDolls).Append(_body))
        {
            if (doll is not { } uid)
                continue;

            if (_playingMotion && doll != _body)
                _bodies.ShowFrames(uid, _motion.Trigger, null, _motion.Number);
            else if (PoseFrame != null)
                _bodies.ShowFrames(uid, _motion.Trigger, _pose, _motion.Number);
            else if (doll != _body)
                _bodies.Idle(uid);
            else
                _bodies.Stand(uid);
        }
    }

    /// <summary>Remakes the faint picture of the frame before the one picked; the first one's is the last.</summary>
    private void UpdateGhost()
    {
        _ghost?.Dispose();
        _ghost = null;
        if (PoseFrame == null || !_ghostBox.Pressed || _doc.Body is not { } body || MotionFrames is not { } frames)
            return;

        var before = frames.Count > 1 ? BodyRigPose.Apply(body, frames[(_pose + frames.Count - 1) % frames.Count]) : body;
        var parts = CustomMarkingSystem.RigOrder(before, Facing).Where(part => !_hidden.Contains(part)).ToList();
        _ghost = _stack.Load(BodyRigRules.Tint(before, Skin, Eyes), parts, Facing);
    }

    private void DrawGhost(DrawingHandleScreen handle)
    {
        if (_ghost != null && _mode is StudioMode.Draw or StudioMode.Arrange)
            handle.DrawTextureRect(_ghost, _canvas.PixelSizeBox, Color.White.WithAlpha(GhostAlpha));
    }
}
