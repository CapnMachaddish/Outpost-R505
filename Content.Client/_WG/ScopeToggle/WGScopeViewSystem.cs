using System.Numerics;
using Content.Client.Movement.Components;
using Content.Client.Movement.Systems;
using Content.Shared._WG.ScopeToggle;
using Content.Shared.Camera;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Client._WG.ScopeToggle;

/// <summary>Moves the view out to the cursor when a scope goes on, and back when it goes off.</summary>
public sealed partial class WGScopeViewSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private const float MoveSeconds = 0.4f;

    private static readonly AudioParams SoundParams = AudioParams.Default.WithVolume(-4f).WithVariation(0.05f);
    private static readonly SoundSpecifier OnSound = new SoundPathSpecifier("/Audio/_WG/ScopeToggle/scope_on.ogg", SoundParams);
    private static readonly SoundSpecifier OffSound = new SoundPathSpecifier("/Audio/_WG/ScopeToggle/scope_off.ogg", SoundParams);

    public override void Initialize()
    {
        base.Initialize();

        UpdatesBefore.Add(typeof(ContentEyeSystem));
        SubscribeLocalEvent<WGScopeViewComponent, GetEyeOffsetEvent>(OnGetEyeOffset);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_player.LocalEntity is not { } user)
            return;

        var gun = CompOrNull<WGScopedInComponent>(user)?.Gun;
        if (!TryComp<WGScopeViewComponent>(user, out var view))
        {
            if (gun == null)
                return;

            view = AddComp<WGScopeViewComponent>(user);
        }

        if (view.Gun != gun)
        {
            view.Gun = gun;
            view.Start = view.Offset;
            view.Elapsed = 0f;
            _audio.PlayGlobal(gun == null ? OffSound : OnSound, user);
        }

        view.Elapsed += frameTime;
        var progress = MathF.Min(view.Elapsed / MoveSeconds, 1f);
        var target = CompOrNull<EyeCursorOffsetComponent>(gun)?.CurrentPosition ?? Vector2.Zero;
        view.Offset = Vector2.Lerp(view.Start, target, Easings.OutCubic(progress));

        if (gun == null && progress >= 1f)
            RemComp<WGScopeViewComponent>(user);
    }

    private void OnGetEyeOffset(Entity<WGScopeViewComponent> ent, ref GetEyeOffsetEvent args)
    {
        args.Offset += ent.Comp.Offset;
    }
}
