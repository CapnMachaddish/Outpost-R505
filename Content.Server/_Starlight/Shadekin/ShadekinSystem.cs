using Content.Shared.Humanoid;
using Content.Shared.Overlays; // WOLFGATE(Species): Wolfgate already has NightVisionComponent here
using Content.Shared.NightVision; // WOLFGATE(Species)
using Content.Shared._WG.Augments; // WOLFGATE(Augments)
using Content.Server._WG.RaceShadekin; // WOLFGATE(RaceShadekin)
using Content.Server._WG.Performance; // WOLFGATE(Performance)
using Content.Shared.Alert;
using System.Linq;
using Robust.Server.GameObjects;
using Content.Shared.Examine;
using Robust.Server.Containers;
using Content.Shared._Starlight.Shadekin;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Movement.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Damage;
using Robust.Shared.Timing;
using Content.Shared._Starlight.NullSpace;
using Content.Shared.Actions;
using Content.Shared.Popups;
using Content.Shared.Inventory;
using Robust.Shared.Random;
using Content.Server._Starlight.NullSpace;
using Content.Server.Stunnable;
using Content.Server.DoAfter;
using Content.Shared.Ensnaring;
using Robust.Shared.Audio.Systems;

namespace Content.Server._Starlight.Shadekin;

public sealed partial class ShadekinSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly AlertsSystem _alerts = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly ExamineSystemShared _examine = default!;
    [Dependency] private readonly ContainerSystem _container = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly MovementSpeedModifierSystem _speed = default!;
    [Dependency] private readonly SharedActionsSystem _actionsSystem = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly InventorySystem _inventorySystem = default!;
    [Dependency] private readonly SharedMapSystem _mapSystem = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly NullSpacePhaseSystem _nullspace = default!;
    [Dependency] private readonly StunSystem _stunSystem = default!;
    [Dependency] private readonly DoAfterSystem _doAfterSystem = default!;
    [Dependency] private readonly SharedEnsnareableSystem _ensnareable = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly EyeSystem _eye = default!;
    [Dependency] private SharedNightVisionSystem _nightVision = default!; // WOLFGATE(Species)
    [Dependency] private WGThermalTintsSystem _wgThermalTints = default!; // WOLFGATE(Augments): augment night vision outranks the light check
    [Dependency] private WGShadekinShadeSystem _wgShade = default!; // WOLFGATE(RaceShadekin)
    [Dependency] private WGLightIndexSystem _wgLightIndex = default!; // WOLFGATE(Performance): finds lights without walking everything in range
    private readonly List<Entity<PointLightComponent>> _wgLights = new(); // WOLFGATE(Performance): reused by GetLightExposure

    private TimeSpan _nextUpdate = TimeSpan.Zero;
    private TimeSpan _updateCooldown = TimeSpan.FromSeconds(1f);

    private sealed class LightCone
    {
        public float Direction { get; set; }
        public float InnerWidth { get; set; }
        public float OuterWidth { get; set; }
    }
    private readonly Dictionary<string, List<LightCone>> lightMasks = new()
    {
        ["/Textures/Effects/LightMasks/cone.png"] = new List<LightCone>
    {
        new LightCone { Direction = 0, InnerWidth = 30, OuterWidth = 60 }
    },
        ["/Textures/Effects/LightMasks/double_cone.png"] = new List<LightCone>
    {
        new LightCone { Direction = 0, InnerWidth = 30, OuterWidth = 60 },
        new LightCone { Direction = 180, InnerWidth = 30, OuterWidth = 60 }
    },
        ["/Textures/_NF/Effects/LightMasks/beam.png"] = new List<LightCone>
    {
        new LightCone { Direction = 0, InnerWidth = 7.5f, OuterWidth = 15f }
    }
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShadekinComponent, ComponentShutdown>((Entity<ShadekinComponent> ent, ref ComponentShutdown _) => RemComp<BrighteyeComponent>(ent)); // WOLFGATE(EngineCompat): engine v297 raises ComponentShutdown by-ref
        SubscribeLocalEvent<ShadekinComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshMovementSpeedModifiers);
        SubscribeLocalEvent<ShadekinComponent, NullSpaceShuntEvent>(NullSpaceShunt);
        SubscribeLocalEvent<ShadekinComponent, BeforeDamageChangedEvent>((uid, _, args) => args.Damage.DamageDict["Asphyxiation"] = 0);

        InitializeBrighteye();
        InitializeAbilities();
    }

    private void NullSpaceShunt(EntityUid uid, ShadekinComponent component, NullSpaceShuntEvent args)
    {
        _audio.PlayPvs(component.CutoffSound, uid);
        _popup.PopupEntity(Loc.GetString("shadekin-shunt"), uid, uid, PopupType.LargeCaution);
        _stunSystem.TryKnockdown(uid, TimeSpan.FromSeconds(1), true);
    }

    public void UpdateAlert(EntityUid uid, ShadekinComponent component, short state)
    {
        _alerts.ShowAlert(uid, component.ShadekinAlert, state);
    }

    private Angle GetAngle(EntityUid lightUid, SharedPointLightComponent lightComp, EntityUid targetUid)
    {
        var (lightPos, lightRot) = _transform.GetWorldPositionRotation(lightUid);
        lightPos += lightRot.RotateVec(lightComp.Offset);

        var (targetPos, targetRot) = _transform.GetWorldPositionRotation(targetUid);

        var mapDiff = targetPos - lightPos;

        var oppositeMapDiff = (-lightRot).RotateVec(mapDiff);
        var angle = oppositeMapDiff.ToWorldAngle();

        if ((double.IsNaN(angle.Theta) && _transform.ContainsEntity(targetUid, lightUid)) || _transform.ContainsEntity(lightUid, targetUid))
        {
            angle = 0f;
        }

        return angle;
    }

    /// <summary>
    /// Return an illumination float value with is how many "energy" of light is hitting our ent.
    /// WARNING: This function might be expensive, Avoid calling it too much and CACHE THE RESULT!
    /// </summary>
    /// <param name="uid"></param>
    /// <returns></returns>
    public float GetLightExposure(EntityUid uid)
    {
        var illumination = 0f;

        var shadeQuery = _lookup.GetEntitiesInRange<ShadegenComponent>(Transform(uid).Coordinates, 10); // Why 10 when theres different ranges? because light check does not go above 20.

        foreach (var shadegen in shadeQuery)
            if (_transform.InRange(Transform(uid).Coordinates, Transform(shadegen.Owner).Coordinates, shadegen.Comp.Range))
                return illumination;

        var wgTargetPos = _transform.GetMapCoordinates(uid); // WOLFGATE(Performance): for the range test below
        // WOLFGATE(Performance) START: the lookup walked every wall, cable and pocket within 10 m for its lights
        // var lightQuery = _lookup.GetEntitiesInRange<PointLightComponent>(Transform(uid).Coordinates, 10, LookupFlags.All | LookupFlags.Approximate);
        _wgLights.Clear();
        _wgLightIndex.GetLights(wgTargetPos, 10, _wgLights);
        // WOLFGATE END
        var wgDusk = 0f; // WOLFGATE(RaceShadekin): the strongest dusk lamp in reach
        foreach (var light in _wgLights) // WOLFGATE(Performance): was lightQuery
        {
            // WOLFGATE(Performance) START: cheap tests first, and no occlusion ray to a light whose radius can't reach
            // InRangeUnOccluded below fails the same lights, after casting its ray; most lights in 10 m are out of reach.
            if (!light.Comp.Enabled || light.Comp.Radius < 1 || light.Comp.Energy <= 0)
                continue;

            var wgLightPos = _transform.GetMapCoordinates(light.Owner);
            if (wgLightPos.MapId != wgTargetPos.MapId
                || (wgLightPos.Position - wgTargetPos.Position).Length() > light.Comp.Radius + 0.01f)
                continue;
            // WOLFGATE END

            if (HasComp<DarkLightComponent>(light.Owner) || HasComp<ShadegenAffectedComponent>(light.Owner))
                continue;

            if (!light.Comp.Enabled
                || light.Comp.Radius < 1
                || light.Comp.Energy <= 0)
                continue;

            // Check if our entity is in a container with OccludesLight, if yes, is it the same as the light?
            if (_container.TryGetContainingContainer(uid, out var uidcontainer) && uidcontainer.OccludesLight && !_container.IsInSameOrNoContainer(uid, light.Owner))
                continue;

            // Same as above but this time we check the light entity instead of our entity.
            if (_container.TryGetContainingContainer(light.Owner, out var lightcontainer) && lightcontainer.OccludesLight && !_container.IsInSameOrNoContainer(uid, light.Owner))
                continue;

            if (!_examine.InRangeUnOccluded(light, uid, light.Comp.Radius, null))
                continue;

            // WOLFGATE(RaceShadekin) START: a dusk lamp keeps a place out of the dark, but never makes it brighter
            if (_wgShade.DuskExposure(light.Owner) is { } wgExposure)
            {
                wgDusk = Math.Max(wgDusk, wgExposure);
                continue;
            }
            // WOLFGATE END

            Transform(uid).Coordinates.TryDistance(EntityManager, Transform(light).Coordinates, out var dist);

            var denom = dist / light.Comp.Radius;
            var attenuation = 1 - (denom * denom);
            var calculatedLight = 0f;

            if (light.Comp.LightMask is { } mask && lightMasks.TryGetValue(ProtoMan.Index(mask).MaskPath.ToString(), out var cones))
            {
                var angleToTarget = GetAngle(light, light.Comp, uid);
                foreach (var cone in cones)
                {
                    var coneLight = 0f;
                    var angleAttenuation = (float)Math.Min((float)Math.Max(cone.OuterWidth - angleToTarget, 0f), cone.InnerWidth) / cone.OuterWidth;

                    if (angleToTarget.Degrees - cone.Direction > cone.OuterWidth)
                        continue;
                    else if (angleToTarget.Degrees - cone.Direction > cone.InnerWidth
                        && angleToTarget.Degrees - cone.Direction < cone.OuterWidth)
                        coneLight = light.Comp.Energy * attenuation * attenuation * angleAttenuation;
                    else
                        coneLight = light.Comp.Energy * attenuation * attenuation;

                    calculatedLight = Math.Max(calculatedLight, coneLight);
                }
            }
            else
                calculatedLight = light.Comp.Energy * attenuation * attenuation;

            illumination += calculatedLight; //Math.Max(illumination, calculatedLight);
        }

        return Math.Max(illumination, wgDusk); // WOLFGATE(RaceShadekin): dusk lamps
    }

    private void SetPassiveBuff(EntityUid uid, ShadekinState shadekinState)
    {
        if (!TryComp<PassiveDamageComponent>(uid, out var passive))
            return;

        if (shadekinState == ShadekinState.Annoying ||
            shadekinState == ShadekinState.High ||
            shadekinState == ShadekinState.Extreme)
        {
            passive.DamageCap = 1;
        }
        else if (shadekinState == ShadekinState.Low)
        {
            passive.DamageCap = 20;
            passive.AllowedStates.Clear();
            passive.AllowedStates.Add(MobState.Alive);
            passive.Interval = 1f;
        }
        else if (shadekinState == ShadekinState.Dark)
        {
            passive.DamageCap = 0;
            passive.AllowedStates.Clear();
            passive.AllowedStates.Add(MobState.Alive);
            passive.AllowedStates.Add(MobState.Critical);
            passive.AllowedStates.Add(MobState.Dead);
            passive.Interval = 0.5f;
        }
    }

    private void ApplyLightDamage(EntityUid uid, float dmg)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict.Add("Heat", dmg);
        _damageable.TryChangeDamage(uid, damage, true, false);
    }

    private void OnRefreshMovementSpeedModifiers(EntityUid uid, ShadekinComponent component, RefreshMovementSpeedModifiersEvent args)
    {
        if (component.CurrentState == ShadekinState.High || component.CurrentState == ShadekinState.Extreme)
        {
            if (!TryComp<MovementSpeedModifierComponent>(uid, out var movement))
                return;

            var sprintDif = movement.BaseWalkSpeed / movement.BaseSprintSpeed;
            args.ModifySpeed(1f, sprintDif);
        }
    }

    private void ToggleNightVision(EntityUid uid, ShadekinState shadekinState)
    {
        // WOLFGATE(Species): Wolfgate's night vision starts disabled, so adding the component never showed anything.
        // Keep the component, and the look set in YAML, and switch it with the light level instead.
        var nightVision = EnsureComp<NightVisionComponent>(uid);
        // WOLFGATE(Augments): night-vision eyes on a phosphor keep it on in the light
        // WOLFGATE(RaceShadekin): a shade hood covers the eyes
        _nightVision.SetEnabled((uid, nightVision), (shadekinState == ShadekinState.Dark || _wgThermalTints.InNightVision(uid)) && !_wgShade.EyesCovered(uid));
    }

    /// <summary>
    /// Maps a raw light-exposure value to a discrete <see cref="ShadekinState"/> using the supplied
    /// thresholds (ascending exposure -> state). Any value below the lowest threshold is <see cref="ShadekinState.Dark"/>.
    /// Shared by LightSensitivitySystem so non-shadekins bucket light identically to shadekins, off the same data.
    /// </summary>
    public static ShadekinState GetLightExposureLevel(SortedDictionary<FixedPoint2, ShadekinState> thresholds, float rawExposure)
    {
        var state = ShadekinState.Dark;
        foreach (var (threshold, shadekinState) in thresholds)
        {
            if (rawExposure < threshold)
                break;

            state = shadekinState;
        }

        return state;
    }

    private void CheckThresholds(EntityUid uid, ShadekinComponent component, float lightExposure)
    {
        var wgWas = component.CurrentState; // WOLFGATE(Performance)
        component.CurrentState = _wgShade.Felt(uid, GetLightExposureLevel(component.Thresholds, lightExposure)); // WOLFGATE(RaceShadekin): open daylight counts too
        UpdateAlert(uid, component, (short) component.CurrentState);
        if (component.CurrentState != wgWas) // WOLFGATE(Performance): it was sent to everyone near each second, changed or not
            Dirty(uid, component);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ShadekinComponent>();
        while (query.MoveNext(out var uid, out var component))
        {
            if (_timing.CurTime < component.NextUpdate)
                continue;

            component.NextUpdate = _timing.CurTime + component.UpdateCooldown;

            var lightExposure = 0f;

            if (HasComp<NullSpaceComponent>(uid)) // Were in NullSpace, NullSpace is dark... and "The Dark" is dark too!
            {
                // I had a brain moment, apprently if one is false its does not check for the other?
            }
            else
                lightExposure = GetLightExposure(uid);

            var wgWas = component.CurrentState; // WOLFGATE(Performance)
            CheckThresholds(uid, component, lightExposure);

            ToggleNightVision(uid, component.CurrentState);
            SetPassiveBuff(uid, component.CurrentState);
            // WOLFGATE(Performance): High and Extreme slow by the base speeds, which can change with no word of it
            if (component.CurrentState != wgWas || component.CurrentState is ShadekinState.High or ShadekinState.Extreme)
                _speed.RefreshMovementSpeedModifiers(uid);

            if (component.CurrentState == ShadekinState.Extreme)
                ApplyLightDamage(uid, 1);
        }
    }
}
