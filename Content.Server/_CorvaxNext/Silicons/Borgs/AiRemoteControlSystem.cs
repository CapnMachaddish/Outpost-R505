// SPDX-FileCopyrightText: 2025 GoobBot <uristmchands@proton.me>
// SPDX-FileCopyrightText: 2025 ImHoks <142083149+ImHoks@users.noreply.github.com>
// SPDX-FileCopyrightText: 2025 ImHoks <imhokzzzz@gmail.com>
// SPDX-FileCopyrightText: 2025 KillanGenifer <killangenifer@gmail.com>
// SPDX-FileCopyrightText: 2025 gluesniffler <159397573+gluesniffler@users.noreply.github.com>
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Radio.Components;
using Content.Server.Silicons.Laws;
using Content.Server._WG.Cyborgs; // WOLFGATE(Cyborgs)
using Content.Server._WG.AiStations; // WOLFGATE(AiStations)
using Content.Shared._CorvaxNext.Silicons.Borgs;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared.Actions;
using Content.Shared.Mind;
using Content.Shared.Shuttles.Components; // WOLFGATE(Cyborgs)
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationAi;
using Content.Shared.Verbs;
using Robust.Shared.Map; // Mono
using Robust.Server.GameObjects;
using Robust.Shared.Player;
using System.Threading.Tasks.Dataflow;

namespace Content.Server._CorvaxNext.Silicons.Borgs;

public sealed partial class AiRemoteControlSystem : SharedAiRemoteControlSystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SiliconLawSystem _lawSystem = default!;
    [Dependency] private SharedStationAiSystem _stationAiSystem = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private UserInterfaceSystem _userInterface = default!;
    [Dependency] private SharedTransformSystem _xformSystem = default!;

    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private WGAiRemoteLinkSystem _aiLink = default!; // WOLFGATE(Cyborgs)
    [Dependency] private WGAiShellDeathSystem _wgShellDeath = default!; // WOLFGATE(Cyborgs)
    [Dependency] private WGAiStationSystem _wgAiStations = default!; // WOLFGATE(AiStations)

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AiRemoteControllerComponent, ReturnMindIntoAiEvent>(OnReturnMindIntoAi);
        SubscribeLocalEvent<AiRemoteControllerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<AiRemoteControllerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<AiRemoteControllerComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<StationAiHeldComponent, AiRemoteControllerComponent.RemoteDeviceActionMessage>(OnUiRemoteAction);
        SubscribeLocalEvent<StationAiHeldComponent, ToggleRemoteDevicesScreenEvent>(OnToggleRemoteDevicesScreen);
    }

    private void OnMapInit(Entity<AiRemoteControllerComponent> entity, ref MapInitEvent args)
    {
        var visionComp = EnsureComp<StationAiVisionComponent>(entity.Owner);
        EntityUid? actionEnt = null;

        _actions.AddAction(entity.Owner, ref actionEnt, entity.Comp.BackToAiAction);

        if (actionEnt != null)
            entity.Comp.BackToAiActionEntity = actionEnt.Value;
    }

    private void OnShutdown(Entity<AiRemoteControllerComponent> entity, ref ComponentShutdown args)
    {
        _actions.RemoveAction(entity.Owner, entity.Comp.BackToAiActionEntity);

        var backArgs = new ReturnMindIntoAiEvent();
        backArgs.Performer = entity;

        if (TryComp(entity, out IntrinsicRadioTransmitterComponent? transmitter)
            && entity.Comp.PreviouslyTransmitterChannels != null)
            transmitter.Channels = [.. entity.Comp.PreviouslyTransmitterChannels];

        if (TryComp(entity, out ActiveRadioComponent? activeRadio)
            && entity.Comp.PreviouslyActiveRadioChannels != null)
            activeRadio.Channels = [.. entity.Comp.PreviouslyActiveRadioChannels];

        ReturnMindIntoAi(entity);
    }

    private void OnGetVerbs(Entity<AiRemoteControllerComponent> entity, ref GetVerbsEvent<AlternativeVerb> args)
    {
        var user = args.User;

        if (!TryComp<StationAiHeldComponent>(user, out var stationAiHeldComp))
            return;

        var verb = new AlternativeVerb
        {
            Text = Loc.GetString("ai-remote-control"),
            Act = () => AiTakeControl(user, entity)
        };
        args.Verbs.Add(verb);
    }

    private void OnReturnMindIntoAi(Entity<AiRemoteControllerComponent> entity, ref ReturnMindIntoAiEvent args) =>
        ReturnMindIntoAi(entity);

    public void AiTakeControl(EntityUid ai, EntityUid entity)
    {
        if (!_mind.TryGetMind(ai, out var mindId, out var mind))
            return;

        if (_mind.TryGetMind(entity, out _, out _))
            return;

        // WOLFGATE(CoreUpload): the cyborg of someone who is in an AI core is theirs, and they go back to it their own way
        if (HasComp<Content.Server._WG.CoreUpload.WGEmptyBodyComponent>(entity))
            return;

        if (!TryComp<StationAiHeldComponent>(ai, out var stationAiHeldComp))
            return;

        // WOLFGATE(Cyborgs) START: a core that is loose or without power works nothing
        if (_stationAiSystem.WGLooksFromCore(ai))
            return;
        // WOLFGATE END

        if (!TryComp<AiRemoteControllerComponent>(entity, out var aiRemoteComp))
            return;

        // WOLFGATE(Cyborgs) START: a borg the AI already controlled stays reachable off the core's grid
        // if (!_map.TryFindGridAt(Transform(ai).MapPosition, out var grid, out var _) || Transform(entity).GridUid != grid)
        //     return; // Mono no controlling borgs outside the ai's grid.
        if (!_aiLink.CanReach(ai, entity))
            return;
        // WOLFGATE END

        if (_wgAiStations.RefusesCyborg(ai, entity)) // WOLFGATE(AiStations): another side's station keeps its cyborgs
            return;

        if (_wgShellDeath.RefusesDead(ai, entity)) // WOLFGATE(Cyborgs): moving in a dead cyborg makes a ghost of the AI
            return;

        if (TryComp(entity, out IntrinsicRadioTransmitterComponent? transmitter))
        {
            aiRemoteComp.PreviouslyTransmitterChannels = [.. transmitter.Channels];

            if (TryComp(ai, out IntrinsicRadioTransmitterComponent? stationAiTransmitter))
                transmitter.Channels = [.. stationAiTransmitter.Channels];
        }

        if (TryComp(entity, out ActiveRadioComponent? activeRadio))
        {
            aiRemoteComp.PreviouslyActiveRadioChannels = [.. activeRadio.Channels];

            if (TryComp(ai, out ActiveRadioComponent? stationAiActiveRadio))
                activeRadio.Channels = [.. stationAiActiveRadio.Channels];
        }

        // WOLFGATE(AiCores) START: a device left behind by a destroyed core lost its back-to-AI action
        if (aiRemoteComp.BackToAiActionEntity == null)
            _actions.AddAction(entity, ref aiRemoteComp.BackToAiActionEntity, aiRemoteComp.BackToAiAction);
        // WOLFGATE END

        _userInterface.CloseUserUis<ShuttleConsoleUiKey>(ai); // WOLFGATE(Cyborgs): the AI lets go of the helm, or its core goes on flying the ship

        // WOLFGATE(Cyborgs) START: named first, so what hears the player arrive in the cyborg can tell that an AI drives it
        // _mind.ControlMob(ai, entity);
        // aiRemoteComp.AiHolder = ai;
        // aiRemoteComp.LinkedMind = mindId;
        aiRemoteComp.AiHolder = ai;
        aiRemoteComp.LinkedMind = mindId;
        _mind.ControlMob(ai, entity);
        // WOLFGATE END
        _aiLink.Link(ai, entity); // WOLFGATE(Cyborgs): lets this AI reconnect once the borg leaves the grid

        stationAiHeldComp.CurrentConnectedEntity = entity;

        if (!_stationAiSystem.TryGetCore(ai, out var stationAiCore))
            return;

        _stationAiSystem.SwitchRemoteEntityMode(stationAiCore, false);

        RewriteLaws(ai, entity);
    }

    private void OnToggleRemoteDevicesScreen(EntityUid uid, StationAiHeldComponent component, ToggleRemoteDevicesScreenEvent args)
    {
        if (args.Handled || !TryComp<ActorComponent>(args.Performer, out var actor))
            return;
        args.Handled = true;

        _userInterface.TryToggleUi(uid, RemoteDeviceUiKey.Key, actor.PlayerSession);

        var aiGrid = Transform(uid).GridUid; // Mono
        var query = EntityManager.EntityQueryEnumerator<AiRemoteControllerComponent>();
        var remoteDevices = new List<RemoteDevicesData>();

        while (query.MoveNext(out var queryUid, out var comp))
        {
            // WOLFGATE(Cyborgs) START: list linked borgs off the core's grid too
            // if (Transform(queryUid).GridUid != aiGrid)
            //     continue;
            if (!_aiLink.CanReach(uid, queryUid))
                continue;
            // WOLFGATE END
            var data = new RemoteDevicesData
            {
                NetEntityUid = GetNetEntity(queryUid),
                DisplayName = Comp<MetaDataComponent>(queryUid).EntityName
            };

            remoteDevices.Add(data);
        }

        var state = new RemoteDevicesBuiState(remoteDevices);
        _userInterface.SetUiState(uid, RemoteDeviceUiKey.Key, state);
    }

    private void OnUiRemoteAction(EntityUid uid, StationAiHeldComponent component, AiRemoteControllerComponent.RemoteDeviceActionMessage msg)
    {
        if (msg.RemoteAction == null)
            return;

        var target = GetEntity(msg.RemoteAction?.Target);

        if (!HasComp<AiRemoteControllerComponent>(target))
            return;

        switch (msg.RemoteAction?.ActionType)
        {
            case RemoteDeviceActionEvent.RemoteDeviceActionType.MoveToDevice:
                if (!_stationAiSystem.TryGetCore(uid, out var stationAiCore)
                    || stationAiCore.Comp?.RemoteEntity == null)
                    return;
                _xformSystem.SetCoordinates(stationAiCore.Comp.RemoteEntity.Value, Transform(target.Value).Coordinates);
                break;

            case RemoteDeviceActionEvent.RemoteDeviceActionType.TakeControl:
                AiTakeControl(uid, target.Value);
                break;
        }
    }

    private void RewriteLaws(EntityUid from, EntityUid to)
    {
        if (!TryComp<SiliconLawProviderComponent>(from, out var fromLawsComp))
            return;

        if (!TryComp<SiliconLawProviderComponent>(to, out var toLawsComp))
            return;

        if (fromLawsComp.Lawset == null)
            return;

        var fromLaws = _lawSystem.GetLaws(from);
        _lawSystem.SetLaws(fromLaws.Laws, to, silent: true);
    }
}
