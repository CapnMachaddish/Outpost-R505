using Content.Client._WG.FontAwesome;
using Content.Shared.Movement.Components;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.WalkingSound;

/// <summary>A play/pause icon that repeats a walking sound at running pace until paused or hidden.</summary>
public sealed partial class WGWalkingSoundPreviewButton : Button
{
    private const int IconSize = 10;

    private static readonly float StepInterval =
        new MobMoverComponent().StepSoundMoveDistanceRunning / MovementSpeedModifierComponent.DefaultBaseSprintSpeed;

    [Dependency] private IEntityManager _entMan = default!;

    private float _untilStep;

    /// <summary>The sound of each step, or null for a silent walk.</summary>
    public SoundSpecifier? Sound { get; private set; }

    /// <summary>Whether the steps are being repeated.</summary>
    public bool Playing { get; private set; }

    public WGWalkingSoundPreviewButton()
    {
        IoCManager.InjectDependencies(this);
        OnPressed += _ => SetPlaying(!Playing);
        SetSound(null);
    }

    /// <summary>Changes the sound to preview, mid-play too; null is a silent walk.</summary>
    public void SetSound(SoundSpecifier? sound)
    {
        if (sound != null && sound == Sound)
            return;

        Sound = sound;
        Disabled = sound == null;
        SetPlaying(Playing && sound != null);
    }

    /// <summary>Starts or pauses the steps.</summary>
    public void SetPlaying(bool playing)
    {
        Playing = playing;
        _untilStep = 0f;
        WGFontAwesome.SetIcon(Label, playing ? "pause" : "play", IconSize);
        ToolTip = Loc.GetString(Sound == null ? "wg-walking-sound-silent"
            : playing ? "wg-walking-sound-pause"
            : "wg-walking-sound-play");
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!Playing)
            return;

        _untilStep -= args.DeltaSeconds;
        if (_untilStep > 0f)
            return;

        _untilStep = StepInterval;
        _entMan.System<SharedAudioSystem>().PlayGlobal(Sound, Filter.Local(), false);
    }

    /// <summary>A hidden control gets no frame updates, so it has to stop here.</summary>
    protected override void VisibilityChanged(bool newVisible)
    {
        base.VisibilityChanged(newVisible);
        if (!newVisible)
            SetPlaying(false);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        SetPlaying(false);
    }
}
