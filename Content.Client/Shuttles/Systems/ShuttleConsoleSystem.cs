using Content.Shared._WG.LandingGuide; // WOLFGATE(LandingGuide)
using Content.Shared.Input;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Events;
using Content.Shared.Shuttles.Systems;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.GameStates;

namespace Content.Client.Shuttles.Systems
{
    public sealed partial class ShuttleConsoleSystem : SharedShuttleConsoleSystem
    {
        [Dependency] private IInputManager _input = default!;
        [Dependency] private IPlayerManager _playerManager = default!;

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<PilotComponent, ComponentHandleState>(OnHandleState);

            // We don't need to handle BUI events on client-side since the BoundUserInterface class does that

            var shuttle = _input.Contexts.New("shuttle", "common");
            shuttle.AddFunction(ContentKeyFunctions.ShuttleStrafeUp);
            shuttle.AddFunction(ContentKeyFunctions.ShuttleStrafeDown);
            shuttle.AddFunction(ContentKeyFunctions.ShuttleStrafeLeft);
            shuttle.AddFunction(ContentKeyFunctions.ShuttleStrafeRight);
            shuttle.AddFunction(ContentKeyFunctions.ShuttleRotateLeft);
            shuttle.AddFunction(ContentKeyFunctions.ShuttleRotateRight);
            shuttle.AddFunction(ContentKeyFunctions.ShuttleBrake);
            shuttle.AddFunction(ContentKeyFunctions.ShuttleAscend); // Mono
            shuttle.AddFunction(ContentKeyFunctions.ShuttleDescend); // Mono
            shuttle.AddFunction(WGLandingGuideKeys.WGToggleLandingGuide); // WOLFGATE(LandingGuide): the landing guide toggle works while piloting
            shuttle.AddFunction(Content.Shared._WG.ShipFacing.WGShipFacingKeys.WGShuttleFaceCursor); // WOLFGATE(ShipFacing): the facing key works while piloting
            shuttle.AddFunction(Content.Shared._WG.ShipShields.WGShipShieldKeys.WGToggleShipShields); // WOLFGATE(ShipShields): the shield hotkey works while piloting
            shuttle.AddFunction(Content.Shared._WG.ShipShields.WGShipShieldKeys.WGVentShipHeat); // WOLFGATE(ShipShields): the vent hotkey works while piloting
            shuttle.AddFunction(Content.Shared._WG.AiCockpit.WGAiCockpitKeys.WGAiFreeEye); // WOLFGATE(AiCockpit): an AI frees its view while piloting
            // WOLFGATE(Cockpit) START: the fire-group hotkeys work while piloting
            foreach (var key in Content.Shared._WG.Cockpit.WGCockpitKeys.WeaponGroups)
                shuttle.AddFunction(key);
            // WOLFGATE END
            // WOLFGATE(ShipModules) START: the module hotkeys work while piloting
            foreach (var key in Content.Shared._WG.ShipModules.WGShipModuleKeys.Slots)
                shuttle.AddFunction(key);
            // WOLFGATE END
        }

        public override void Shutdown()
        {
            base.Shutdown();
            _input.Contexts.Remove("shuttle");
        }

        protected override void HandlePilotShutdown(EntityUid uid, PilotComponent component, ref ComponentShutdown args) // WOLFGATE(EngineCompat): engine v297 raises ComponentShutdown by-ref
        {
            base.HandlePilotShutdown(uid, component, ref args); // WOLFGATE(EngineCompat): engine v297 raises ComponentShutdown by-ref
            if (_playerManager.LocalEntity != uid) return;

            _input.Contexts.SetActiveContext("human");
        }

        private void OnHandleState(EntityUid uid, PilotComponent component, ref ComponentHandleState args)
        {
            if (args.Current is not PilotComponentState state) return;

            var console = EnsureEntity<PilotComponent>(state.Console, uid);

            if (console == null)
            {
                component.Console = null;
                _input.Contexts.SetActiveContext("human");
                return;
            }

            if (!HasComp<ShuttleConsoleComponent>(console))
            {
                Log.Warning($"Unable to set Helmsman console to {console}");
                return;
            }

            component.Console = console;
            ActionBlockerSystem.UpdateCanMove(uid);
            _input.Contexts.SetActiveContext("shuttle");
        }
    }
}
