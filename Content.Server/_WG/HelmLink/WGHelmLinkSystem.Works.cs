using System.Numerics;
using Content.Server.Atmos.Monitor.Components;
using Content.Server.Chat.Systems;
using Content.Server.Power.Components;
using Content.Shared._WG.HelmLink;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.ShipPa;
using Content.Shared.Administration;
using Content.Shared.APC;
using Content.Shared.Chat;
using Content.Shared.Cuffs.Components;
using Content.Shared.Database;
using Content.Shared.Doors.Components;
using Content.Shared.Electrocution;
using Content.Shared.Light.Components;
using Content.Shared.Popups;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;

namespace Content.Server._WG.HelmLink;

public sealed partial class WGHelmLinkSystem
{
    /// <summary>How far from what it looks at a loudspeaker can be to speak from it, in tiles.</summary>
    private const float SpeakerRange = 10f;

    private static readonly SpriteSpecifier BoltIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/lock.svg.192dpi.png"));
    private static readonly SpriteSpecifier LightIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/light.svg.192dpi.png"));

    private void InitializeWorks()
    {
        SubscribeLocalEvent<WGHelmLinkComponent, GetVerbsEvent<InnateVerb>>(OnGetWorkVerbs);
        SubscribeLocalEvent<WGHelmLinkComponent, EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<WGHelmLinkComponent, ElectrocutionAttemptEvent>(OnShock);
        SubscribeLocalEvent<BoundUserInterfaceMessageAttempt>(OnWindowMessage);
    }

    /// <summary>Doors, air alarms and APCs, and no other machine: no helm, gunnery, turret control or console of any kind.</summary>
    protected override bool MayTouch(EntityUid pilot, EntityUid target)
    {
        return (HasComp<DoorComponent>(target) || HasComp<AirAlarmComponent>(target) || HasComp<ApcComponent>(target))
               && !(TryComp<StationAiWhitelistComponent>(target, out var wire) && !wire.Enabled);
    }

    /// <summary>A live door across the ship can't shock a body that isn't touching it.</summary>
    private void OnShock(Entity<WGHelmLinkComponent> ent, ref ElectrocutionAttemptEvent args)
    {
        if (args.SourceUid is { } source && !TerminatingOrDeleted(source) && HasComp<ElectrifiedComponent>(source)
            && !_transform.InRange(Transform(ent).Coordinates, Transform(source).Coordinates, CableLength))
            args.Cancel();
    }

    /// <summary>Whether something is on the same ship and in sight of a camera or the helm.</summary>
    private bool InView(EntityUid pilot, EntityUid target)
    {
        return !TerminatingOrDeleted(target)
               && Transform(target).GridUid is { } grid && grid == Transform(pilot).GridUid
               && _interaction.InRangeUnobstructed(pilot, target);
    }

    /// <summary>
    /// The windows it opens are an air alarm's, which checks its card itself, and an APC's, which it can only read. Opening a window is a
    /// message too, so an APC takes that one for its power window and no other. Closing one is never asked about.
    /// </summary>
    private void OnWindowMessage(ref BoundUserInterfaceMessageAttempt args)
    {
        if (!HasComp<WGHelmLinkComponent>(args.Actor))
            return;

        var reading = args.Message is OpenBoundInterfaceMessage && args.UiKey is ApcUiKey;
        if (!MayTouch(args.Actor, args.Target) || HasComp<ApcComponent>(args.Target) && !reading)
            args.Cancel();
    }

    private void OnGetWorkVerbs(Entity<WGHelmLinkComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!CanWork(ent))
            return;

        var target = args.Target;
        if (TryComp<DoorBoltComponent>(target, out var bolt) && MayTouch(ent, target) && InView(ent, target))
        {
            var down = !bolt.BoltsDown;
            args.Verbs.Add(new InnateVerb
            {
                Text = Loc.GetString(down ? "wg-helm-verb-bolt" : "wg-helm-verb-unbolt"),
                Icon = BoltIcon,
                Act = () => TryBolt(ent, target, down),
            });
        }

        if (TryComp<PoweredLightComponent>(target, out var light) && InView(ent, target))
        {
            var on = !light.On;
            args.Verbs.Add(new InnateVerb
            {
                Text = Loc.GetString(on ? "wg-helm-verb-light-on" : "wg-helm-verb-light-off"),
                Icon = LightIcon,
                Act = () => TryLight(ent, target, on),
            });
        }
    }

    /// <summary>Works a door's bolts, for someone whose own card opens that door. One the owner has sealed stays as it is.</summary>
    public bool TryBolt(Entity<WGHelmLinkComponent> pilot, EntityUid door, bool down)
    {
        if (!CanWork(pilot) || !MayTouch(pilot, door) || !InView(pilot, door) || !TryComp<DoorBoltComponent>(door, out var bolt))
            return false;

        if (_access.GetRule(door) == WGDoorAccessRule.Sealed || !_reader.IsAllowed(pilot, door))
        {
            Tell(pilot, "wg-helm-door-denied", PopupType.MediumCaution);
            return false;
        }

        if (bolt.BoltWireCut || !_doors.TrySetBoltDown((door, bolt), down, pilot))
        {
            Tell(pilot, "wg-helm-door-dead", PopupType.MediumCaution);
            return false;
        }

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(pilot):player} {(down ? "bolted" : "unbolted")} {ToPrettyString(door):door} from the helm");
        return true;
    }

    /// <summary>Switches a light on or off.</summary>
    public bool TryLight(Entity<WGHelmLinkComponent> pilot, EntityUid light, bool on)
    {
        if (!CanWork(pilot) || !InView(pilot, light) || !TryComp<PoweredLightComponent>(light, out var comp) || comp.On == on)
            return false;

        _lights.SetState(light, on, comp);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(pilot):player} switched {ToPrettyString(light):light} {(on ? "on" : "off")} from the helm");
        return true;
    }

    /// <summary>
    /// Whether someone is plugged in and free to work the ship. Verbs run without the usual interaction check, as the link cancels
    /// that for anything it doesn't list.
    /// </summary>
    private bool CanWork(Entity<WGHelmLinkComponent> pilot)
    {
        return !TerminatingOrDeleted(pilot) && pilot.Comp.LifeStage == ComponentLifeStage.Running
               && !IsOut(pilot) && !HasComp<StunnedComponent>(pilot) && !HasComp<AdminFrozenComponent>(pilot)
               && !(TryComp<CuffableComponent>(pilot, out var cuffs) && cuffs.CuffedHandCount > 0);
    }

    /// <summary>
    /// What they say aloud also comes from the loudspeaker nearest to where they look. A whisper stays at the body, and
    /// what goes out on the radio goes only there.
    /// </summary>
    private void OnSpoke(Entity<WGHelmLinkComponent> ent, ref EntitySpokeEvent args)
    {
        if (args.IsWhisper || args.Channel != null || NearestSpeaker(ent) is not { } speaker)
            return;

        var voice = new TransformSpeakerNameEvent(ent, Name(ent));
        RaiseLocalEvent(ent, voice);
        _chat.TrySendInGameICMessage(speaker, args.Message, InGameICChatType.Speak, ChatTransmitRange.GhostRangeLimitNoAdminCheck,
            hideLog: true,
            nameOverride: Loc.GetString("wg-helm-voice", ("name", voice.VoiceName)),
            checkRadioPrefix: false,
            ignoreActionBlocker: true,
            languageOverride: args.Language);
    }

    /// <summary>The working loudspeaker closest to the view, or null when none is near or the view is beside the body, which can be heard.</summary>
    private EntityUid? NearestSpeaker(Entity<WGHelmLinkComponent> ent)
    {
        if (Transform(ent).GridUid is not { } ship || TerminatingOrDeleted(ent.Comp.Eye))
            return null;

        var body = _transform.GetWorldPosition(ent.Owner);
        var eye = _transform.GetWorldPosition(ent.Comp.Eye);
        if (Vector2.Distance(body, eye) < SpeakerRange / 2f)
            return null;

        EntityUid? best = null;
        var nearest = SpeakerRange;
        foreach (var speaker in _pa.GetSpeakers(ship))
        {
            var distance = Vector2.Distance(_transform.GetWorldPosition(speaker.Owner), eye);
            if (distance >= nearest || !_pa.IsFunctional(speaker))
                continue;

            nearest = distance;
            best = speaker.Owner;
        }

        return best;
    }
}
