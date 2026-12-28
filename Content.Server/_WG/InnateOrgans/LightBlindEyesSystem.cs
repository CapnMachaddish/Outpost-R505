using Content.Server._Starlight.Shadekin;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Overlays;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Server._WG.InnateOrgans;

/// <summary>Blinds eyes made for the dark by how much light falls on them while their night vision is on. The client draws the glare itself.</summary>
public sealed partial class LightBlindEyesSystem : EntitySystem
{
    [Dependency] private BlurryVisionSystem _blur = default!;
    [Dependency] private GlareAimSystem _aim = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ShadekinSystem _light = default!;
    [Dependency] private ShadedEyesSystem _shade = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLightBlindEyesComponent, GetBlurEvent>(OnGetBlur);
        SubscribeLocalEvent<WGLightBlindEyesComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnGetBlur(Entity<WGLightBlindEyesComponent> ent, ref GetBlurEvent args)
    {
        args.Blur += BlurOf(ent);
    }

    private void OnShutdown(Entity<WGLightBlindEyesComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            SetGlare(ent, 0f);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WGLightBlindEyesComponent>();
        while (query.MoveNext(out var uid, out var eyes))
        {
            if (_timing.CurTime < eyes.NextCheck)
                continue;

            eyes.NextCheck = _timing.CurTime + eyes.Interval;
            eyes.SettledAt ??= _timing.CurTime + eyes.SettleTime;
            if (!eyes.Settled && _timing.CurTime >= eyes.SettledAt)
            {
                eyes.Settled = true;
                Dirty(uid, eyes);
            }

            SetGlare((uid, eyes), _shade.Shade(uid) ? 0f : GlareAt((uid, eyes), _light.GetLightExposure(uid)));
        }
    }

    /// <summary>The blur the glare gives, in half steps.</summary>
    private static float BlurOf(Entity<WGLightBlindEyesComponent> ent)
    {
        return MathF.Ceiling(ent.Comp.Glare * ent.Comp.MaxBlur * 2f) / 2f;
    }

    /// <summary>
    /// The glare an amount of light gives, in tenths so that walking about doesn't change it all the time. None while night vision is off.
    /// </summary>
    public float GlareAt(Entity<WGLightBlindEyesComponent> ent, float light)
    {
        if (light <= ent.Comp.Threshold || !TryComp<NightVisionComponent>(ent, out var vision) || !vision.Enabled)
            return 0f;

        var glare = (light - ent.Comp.Threshold) / (ent.Comp.FullLight - ent.Comp.Threshold) + ent.Comp.NightVisionGlare;
        return MathF.Min(1f, MathF.Ceiling(glare * 10f) / 10f);
    }

    private void SetGlare(Entity<WGLightBlindEyesComponent> ent, float glare)
    {
        var before = ent.Comp.Glare;
        if (MathHelper.CloseTo(before, glare))
            return;

        if (ent.Comp.Settled && glare - before >= ent.Comp.SearJump)
            _popup.PopupEntity(Loc.GetString("wg-light-sear"), ent, ent, PopupType.MediumCaution);
        else if (ent.Comp.Settled && before == 0f)
            _popup.PopupEntity(Loc.GetString("wg-light-blind"), ent, ent, PopupType.SmallCaution);

        ent.Comp.Glare = glare;
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            Dirty(ent);
        _blur.UpdateBlurMagnitude(ent.Owner);
        _aim.RefreshGun(ent);
    }
}
