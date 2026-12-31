using System.Linq;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.BodyRig;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

// The Animate room: which animation is worked on, its frames and what is set for it, or the frames of a marking.
public sealed partial class CharacterStudioWindow
{
    private Control _animateArrange = default!;
    private Label _poseNameLabel = default!;
    private Control _dropRow = default!;
    private Button _frameItems = default!;
    private Control _markingOrder = default!;

    private Control BuildAnimateRoom()
    {
        BuildPoseSettings();
        BuildStride();
        BuildPoseFrames();
        _animateArrange = Column();
        _posePanel = Column(
            ToolField("animation", _motionPick),
            Row(_newPose, _newLoop),
            _poseSettings,
            Mark("make-frames", _makeMotion),
            _poseControls,
            _strideRow,
            _movementButton);

        var fold = MakeFold("animate");
        _markingOrder = ToolField("marking-order", Row(_reverseFrames, _pingPongButton));
        _frameItems = ToolButton("frame-items", () => SetMode(StudioMode.Anchors));
        _dropRow = Row(Wide(_dropPose));
        fold.Put(_poseWalkRow, _loopFollow, BuildCarryPanel(), _frameItems, _markingOrder, _dropRow);
        fold.Count(_poseWalkRow, () => _dropWalk.Visible);
        fold.Count(_loopFollow, () => _loopLeader.SelectedId != 0);
        fold.Count(_carryPanel, () => PickedPart != null && PoseFrame?.Get(_pick.Id) is { } part && (part.Turn[Facing] != 0 || part.Cloth != null));
        fold.Count(_markingOrder, () => PickedMarking?.Art?.PingPong == true);
        return Column(Mark("marking-frames", _frames), _posePanel, _animateArrange, fold);
    }

    /// <summary>Makes the list of animations, and what is set for a pose or a loop.</summary>
    private void BuildPoseSettings()
    {
        _motionPick = new OptionButton { ToolTip = Loc.GetString("wg-character-studio-motion-pick-tooltip") };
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
        _newPose = Wide(ToolButton("new-pose", NewPose));
        _newLoop = Wide(ToolButton("new-loop", NewLoop));
        _makeMotion = TextButton("wg-studio-tool-make-frames", AddPose);

        _poseName = new LineEdit { SelectAllOnFocus = true, IsValid = text => text.Length <= BodyRigRules.MaxNameLength };
        _poseName.OnTextEntered += _ => RenamePose();
        _poseName.OnFocusExit += _ => RenamePose();
        _poseNameLabel = ToolLabel("pose-name");
        _loopWhen = Options<BodyRigWhen>("wg-character-studio-loop-when", when => EditPose(loop => loop.When = when));
        _loopWhen.ToolTip = Loc.GetString("wg-character-studio-loop-when-tooltip");
        _posePlay = Options<BodyRigPlay>("wg-character-studio-pose-play", play =>
        {
            if (PickedPose is { Trigger: BodyRigTrigger.Pose })
                EditBody(body => StudioBody.SetPlay(body, _motion.Number, play));
            else
                EditPose(loop => loop.Play = play);
        });
        _posePlay.ToolTip = Loc.GetString("wg-character-studio-pose-play-tooltip");
        _poseStays = ToolCheck("pose-stays", false, stays => EditPose(pose => pose.Stays = stays));
        _poseFrom = new OptionButton { ToolTip = Loc.GetString("wg-character-studio-pose-from-tooltip") };
        _poseFrom.OnItemSelected += args => EditPose(pose => pose.From = args.Id - 1);

        _poseWalk = Wide(TextButton("wg-character-studio-pose-walk-make", PickWalk));
        _dropWalk = Command("trash", "wg-character-studio-pose-walk-delete", DropWalk);
        _poseWalkRow = ToolRow("pose-walk", Row(_poseWalk, _dropWalk));
        _dropPose = ToolButton("animation-delete", DropPose);
        BuildTiming();
        _poseSettings = Column(
            Mark("loop-name", ToolRow("pose-name", Row(_poseNameLabel, Wide(_poseName)))),
            _loopRow = ToolField("loop-when", _loopWhen),
            _poseFromRow = ToolField("pose-from", _poseFrom),
            _poseEnd = ToolField("pose-end", _posePlay),
            _loopWait,
            _poseStays);
    }

    /// <summary>Makes the frames of the animation worked on, and what can be done to them.</summary>
    private void BuildPoseFrames()
    {
        _poseRow = new WrapContainer { SeparationOverride = 2, CrossSeparationOverride = 2 };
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
        _ghostBox = ToolCheck("last-frame", true, _ => UpdateStack());
        _ghostBox.ToolTip = Loc.GetString("wg-character-studio-motion-ghost-tooltip");
        _poseTime = new FloatSpinBox(0.01f, 2)
        {
            Name = "PoseTime",
            IsValid = seconds => MathF.Round(seconds * 1000) is >= BodyRigRules.MinFrameTime and <= BodyRigRules.MaxFrameTime,
        };
        _poseTime.OnValueChanged += args =>
        {
            // The box says so whenever it loses the keyboard, too.
            var time = (int) MathF.Round(args.Value * 1000);
            if (PoseFrame?.Time != time)
                EditFrame((_, frame) => frame.Time = time);
        };
        _resetPose = ToolButton("reset-part", () =>
        {
            if (PickedPart != null)
                EditFrame((body, frame) => StudioBody.ResetPart(body, frame, _pick.Id));
        });
        _poseTimeRow = ToolField("frame-time", Row(Wide(_poseTime), _poseTimeAll));
        _poseControls = Column(
            Mark("frames", _poseRow),
            Row(ToolRow("play", _playMotion), ToolRow("edit-frames", Row(_addPose, _removePose, _poseEarlier, _poseLater)), _ghostBox),
            _poseTimeRow,
            _resetPose);
    }

    /// <summary>What the animation worked on is called.</summary>
    private string MotionName
    {
        get
        {
            if (PickedPose is { } pose)
                return pose.Name;

            var run = _motion.Trigger == BodyRigTrigger.Walk && BodyRigData.GaitOf(_motion.Number) == BodyRigGait.Run;
            if (WalkedPose >= 0 && _doc.Body?.Animation(BodyRigTrigger.Pose, WalkedPose) is { } kept)
            {
                return Loc.GetString(run ? "wg-character-studio-pose-run-item" : "wg-character-studio-pose-walk-item",
                    ("number", WalkedPose + 1), ("name", kept.Name));
            }

            return Loc.GetString(_motion.Trigger == BodyRigTrigger.Talk ? "wg-character-studio-motion-talk"
                : run ? "wg-character-studio-motion-run"
                : "wg-character-studio-motion-walk");
        }
    }
}