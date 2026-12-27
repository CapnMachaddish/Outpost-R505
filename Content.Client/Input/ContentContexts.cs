using Content.Shared._WG.RMCCore.Input; // WOLFGATE(Xenonids)
using Content.Shared.Input;
using Robust.Shared.Input;

namespace Content.Client.Input
{
    /// <summary>
    ///     Contains a helper function for setting up all content
    ///     contexts, and modifying existing engine ones.
    /// </summary>
    public static class ContentContexts
    {
        public static void SetupContexts(IInputContextContainer contexts)
        {
            var common = contexts.GetContext("common");
            common.AddFunction(ContentKeyFunctions.FocusChat);
            common.AddFunction(ContentKeyFunctions.WGChatNewline); // WOLFGATE(ChatInput): Shift+Enter starts a new line in the chat input
            common.AddFunction(ContentKeyFunctions.FocusLocalChat);
            common.AddFunction(ContentKeyFunctions.FocusEmote);
            common.AddFunction(Content.Shared._WG.Subtle.WGSubtleKeys.WGOpenSubtle); // WOLFGATE(Subtle): opens a new Subtle composer
            common.AddFunction(Content.Shared._WG.Subtle.WGSubtleKeys.WGOpenAgs); // WOLFGATE(Subtle): opens the composer on an AGS, unbound
            common.AddFunction(Content.Shared._WG.QuickSignals.WGQuickSignalKeys.WGOpenQuickSignals); // WOLFGATE(QuickSignals): opens the signal wheel
            // WOLFGATE(ShipBody) START: keys for whoever is a ship
            common.AddFunction(Content.Shared._WG.ShipBody.WGShipBodyKeys.WGShipBodyWheel);
            common.AddFunction(Content.Shared._WG.ShipBody.WGShipBodyKeys.WGShipBodyNod);
            common.AddFunction(Content.Shared._WG.ShipBody.WGShipBodyKeys.WGShipBodyShake);
            // WOLFGATE END
            common.AddFunction(Content.Shared._WG.ChatTabs.WGChatTabsKeys.WGToggleChatCollapse); // WOLFGATE(ChatTabs): collapses the chat window, unbound
            common.AddFunction(ContentKeyFunctions.FocusWhisperChat);
            common.AddFunction(ContentKeyFunctions.FocusRadio);
            common.AddFunction(ContentKeyFunctions.FocusLOOC);
            common.AddFunction(ContentKeyFunctions.FocusOOC);
            common.AddFunction(ContentKeyFunctions.FocusAdminChat);
            common.AddFunction(ContentKeyFunctions.FocusConsoleChat);
            common.AddFunction(ContentKeyFunctions.FocusDeadChat);
            common.AddFunction(ContentKeyFunctions.CycleChatChannelForward);
            common.AddFunction(ContentKeyFunctions.CycleChatChannelBackward);
            common.AddFunction(ContentKeyFunctions.EscapeContext);
            common.AddFunction(ContentKeyFunctions.ExamineEntity);
            common.AddFunction(ContentKeyFunctions.OpenAHelp);
            common.AddFunction(ContentKeyFunctions.OpenConsentWindow); // WOLFGATE(Genitals): consent system
            common.AddFunction(ContentKeyFunctions.OpenAnatomyPanel); // WOLFGATE(Genitals): anatomy panel
            common.AddFunction(ContentKeyFunctions.OpenSectorMap); // WOLFGATE(SectorControl): sector map
            common.AddFunction(Content.Shared._WG.Guidebook.WGGuidebookKeys.WGGuideHelp); // WOLFGATE(Guidebook): opens the guide for the hovered or held thing
            common.AddFunction(ContentKeyFunctions.TakeScreenshot);
            common.AddFunction(ContentKeyFunctions.TakeScreenshotNoUI);
            common.AddFunction(ContentKeyFunctions.ToggleFullscreen);
            common.AddFunction(ContentKeyFunctions.MoveStoredItem);
            common.AddFunction(ContentKeyFunctions.RotateStoredItem);
            common.AddFunction(ContentKeyFunctions.SaveItemLocation);
            common.AddFunction(ContentKeyFunctions.Point);
            // WOLFGATE(VerbHotkeys) START: keys that each run a verb the player names, unbound
            foreach (var key in Content.Shared._WG.VerbHotkeys.WGVerbHotkeyKeys.Slots)
                common.AddFunction(key);
            // WOLFGATE END
            common.AddFunction(ContentKeyFunctions.ToggleStanding); // WD EDIT
            common.AddFunction(ContentKeyFunctions.ToggleFocus); // Mono
            common.AddFunction(ContentKeyFunctions.ZoomOut);
            common.AddFunction(ContentKeyFunctions.ZoomIn);
            common.AddFunction(ContentKeyFunctions.ResetZoom);
            common.AddFunction(ContentKeyFunctions.InspectEntity);
            common.AddFunction(ContentKeyFunctions.ToggleRoundEndSummaryWindow);

            // Not in engine, because engine cannot check for sanbox/admin status before starting placement.
            common.AddFunction(ContentKeyFunctions.EditorCopyObject);

            // Not in engine because the engine doesn't understand what a flipped object is
            common.AddFunction(ContentKeyFunctions.EditorFlipObject);

            // Not in engine so that the RCD can rotate objects
            common.AddFunction(EngineKeyFunctions.EditorRotateObject);

            var human = contexts.GetContext("human");
            human.AddFunction(EngineKeyFunctions.MoveUp);
            human.AddFunction(EngineKeyFunctions.MoveDown);
            human.AddFunction(EngineKeyFunctions.MoveLeft);
            human.AddFunction(EngineKeyFunctions.MoveRight);
            human.AddFunction(EngineKeyFunctions.Walk);
            human.AddFunction(Content.Shared._WG.TurnInPlace.WGTurnInPlaceKeys.WGTurnInPlace); // WOLFGATE(TurnInPlace): hold to turn without moving
            // WOLFGATE(MeleeCombat) START: guard, dodge and attack mode keys
            human.AddFunction(Content.Shared._WG.MeleeCombat.WGMeleeKeys.WGMeleeGuard);
            human.AddFunction(Content.Shared._WG.MeleeCombat.WGMeleeKeys.WGMeleeDodge);
            human.AddFunction(Content.Shared._WG.MeleeCombat.WGMeleeKeys.WGMeleeCycleMode);
            // WOLFGATE END
            // WOLFGATE(PixelShift) START: hold to shift or tilt your sprite, and reset it
            human.AddFunction(Content.Shared._WG.PixelShift.WGPixelShiftKeys.WGPixelShift);
            human.AddFunction(Content.Shared._WG.PixelShift.WGPixelShiftKeys.WGPixelTilt);
            human.AddFunction(Content.Shared._WG.PixelShift.WGPixelShiftKeys.WGPixelShiftReset);
            // WOLFGATE END
            human.AddFunction(ContentKeyFunctions.ShuttleAscend); // Mono / PZN
            human.AddFunction(ContentKeyFunctions.ShuttleDescend);
            human.AddFunction(ContentKeyFunctions.SwapHands);
            human.AddFunction(ContentKeyFunctions.SwapHandsPrevious); // Frontier
            human.AddFunction(Content.Shared._WG.HandSelect.WGHandSelectKeys.WGSelectLeftHand); // WOLFGATE(HandSelect): swap to left hand
            human.AddFunction(Content.Shared._WG.HandSelect.WGHandSelectKeys.WGSelectRightHand); // WOLFGATE(HandSelect): swap to right hand
            human.AddFunction(Content.Shared._WG.CancelInteractions.WGCancelInteractionKeys.WGCancelInteractions); // WOLFGATE(CancelInteractions): cancel own do-afters
            human.AddFunction(ContentKeyFunctions.Drop);
            human.AddFunction(ContentKeyFunctions.WGOfferItem); // WOLFGATE(ExtraInteractions): hold out the active item
            human.AddFunction(ContentKeyFunctions.UseItemInHand);
            human.AddFunction(ContentKeyFunctions.AltUseItemInHand);
            human.AddFunction(ContentKeyFunctions.OpenCharacterMenu);
            human.AddFunction(ContentKeyFunctions.OpenEmotesMenu);
            human.AddFunction(ContentKeyFunctions.OpenLanguageMenu); // Einstein Engines - Language
            human.AddFunction(ContentKeyFunctions.ActivateItemInWorld);
            human.AddFunction(ContentKeyFunctions.ThrowItemInHand);
            human.AddFunction(ContentKeyFunctions.AltActivateItemInWorld);
            human.AddFunction(ContentKeyFunctions.TryPullObject);
            human.AddFunction(ContentKeyFunctions.MovePulledObject);
            human.AddFunction(ContentKeyFunctions.ReleasePulledObject);
            human.AddFunction(ContentKeyFunctions.OpenCraftingMenu);
            human.AddFunction(ContentKeyFunctions.OpenInventoryMenu);
            human.AddFunction(ContentKeyFunctions.SmartEquipBackpack);
            human.AddFunction(ContentKeyFunctions.SmartEquipBelt);
            human.AddFunction(ContentKeyFunctions.SmartEquipPocket1);
            human.AddFunction(ContentKeyFunctions.SmartEquipPocket2);
            human.AddFunction(ContentKeyFunctions.SmartEquipSuitStorage);
            human.AddFunction(ContentKeyFunctions.SmartEquipWallet); // Frontier
            // Mono Edit
            human.AddFunction(ContentKeyFunctions.SmartEquipID);
            human.AddFunction(ContentKeyFunctions.SmartEquipShoes);
            human.AddFunction(ContentKeyFunctions.SmartEquipOuterClothing);
            human.AddFunction(ContentKeyFunctions.EquipBackpack);
            human.AddFunction(ContentKeyFunctions.EquipBelt);
            human.AddFunction(ContentKeyFunctions.EquipPocket1);
            human.AddFunction(ContentKeyFunctions.EquipPocket2);
            human.AddFunction(ContentKeyFunctions.EquipSuitStorage);
            human.AddFunction(ContentKeyFunctions.EquipWallet);
            human.AddFunction(ContentKeyFunctions.EquipID);
            // Mono End
            human.AddFunction(ContentKeyFunctions.OpenBackpack);
            human.AddFunction(ContentKeyFunctions.OpenBelt);
            // Mono
            human.AddFunction(ContentKeyFunctions.OpenPocket1);
            human.AddFunction(ContentKeyFunctions.OpenPocket2);
            human.AddFunction(ContentKeyFunctions.OpenSuitStorage);
            human.AddFunction(ContentKeyFunctions.OpenOuterClothing);
            // Mono End
            human.AddFunction(ContentKeyFunctions.OpenWallet); // Frontier
            human.AddFunction(ContentKeyFunctions.MouseMiddle);
            human.AddFunction(ContentKeyFunctions.RotateObjectClockwise);
            human.AddFunction(ContentKeyFunctions.RotateObjectCounterclockwise);
            human.AddFunction(ContentKeyFunctions.FlipObject);
            human.AddFunction(ContentKeyFunctions.ArcadeUp);
            human.AddFunction(ContentKeyFunctions.ArcadeDown);
            human.AddFunction(ContentKeyFunctions.ArcadeLeft);
            human.AddFunction(ContentKeyFunctions.ArcadeRight);
            human.AddFunction(ContentKeyFunctions.Arcade1);
            human.AddFunction(ContentKeyFunctions.Arcade2);
            human.AddFunction(ContentKeyFunctions.Arcade3);
            // Shitmed Change Start - TODO: Add hands, feet and groin targeting.
            human.AddFunction(ContentKeyFunctions.TargetHead);
            human.AddFunction(ContentKeyFunctions.TargetTorso);
            human.AddFunction(ContentKeyFunctions.TargetLeftArm);
            human.AddFunction(ContentKeyFunctions.TargetLeftHand);
            human.AddFunction(ContentKeyFunctions.TargetRightArm);
            human.AddFunction(ContentKeyFunctions.TargetRightHand);
            human.AddFunction(ContentKeyFunctions.TargetLeftLeg);
            human.AddFunction(ContentKeyFunctions.TargetLeftFoot);
            human.AddFunction(ContentKeyFunctions.TargetRightLeg);
            human.AddFunction(ContentKeyFunctions.TargetRightFoot);
            // Shitmed Change End

            // actions should be common (for ghosts, mobs, etc)
            common.AddFunction(ContentKeyFunctions.OpenActionsMenu);

            foreach (var boundKey in ContentKeyFunctions.GetHotbarBoundKeys())
            {
                common.AddFunction(boundKey);
            }

            var aghost = contexts.New("aghost", "common");
            aghost.AddFunction(EngineKeyFunctions.MoveUp);
            aghost.AddFunction(EngineKeyFunctions.MoveDown);
            aghost.AddFunction(EngineKeyFunctions.MoveLeft);
            aghost.AddFunction(EngineKeyFunctions.MoveRight);
            aghost.AddFunction(EngineKeyFunctions.Walk);
            aghost.AddFunction(ContentKeyFunctions.SwapHands);
            aghost.AddFunction(ContentKeyFunctions.SwapHandsPrevious); // Frontier
            aghost.AddFunction(ContentKeyFunctions.Drop);
            aghost.AddFunction(ContentKeyFunctions.UseItemInHand);
            aghost.AddFunction(ContentKeyFunctions.AltUseItemInHand);
            aghost.AddFunction(ContentKeyFunctions.ActivateItemInWorld);
            aghost.AddFunction(ContentKeyFunctions.ThrowItemInHand);
            aghost.AddFunction(ContentKeyFunctions.AltActivateItemInWorld);
            aghost.AddFunction(ContentKeyFunctions.TryPullObject);
            aghost.AddFunction(ContentKeyFunctions.MovePulledObject);
            aghost.AddFunction(ContentKeyFunctions.ReleasePulledObject);
            aghost.AddFunction(Content.Shared._WG.AdminObserver.WGAdminObserverKeys.WGToggleManifest); // WOLFGATE(AdminObserver): the manifest key works in the admin observer
            aghost.AddFunction(Content.Shared._WG.AdminObserver.WGAdminObserverKeys.WGOpenObserverPanel); // WOLFGATE(AdminObserver): the observer panel key works in the admin observer

            var ghost = contexts.New("ghost", "human");
            ghost.AddFunction(EngineKeyFunctions.MoveUp);
            ghost.AddFunction(EngineKeyFunctions.MoveDown);
            ghost.AddFunction(EngineKeyFunctions.MoveLeft);
            ghost.AddFunction(EngineKeyFunctions.MoveRight);
            ghost.AddFunction(EngineKeyFunctions.Walk);

            common.AddFunction(ContentKeyFunctions.OpenEntitySpawnWindow);
            common.AddFunction(ContentKeyFunctions.OpenSandboxWindow);
            common.AddFunction(ContentKeyFunctions.OpenTileSpawnWindow);
            common.AddFunction(ContentKeyFunctions.OpenDecalSpawnWindow);
            common.AddFunction(ContentKeyFunctions.OpenAdminMenu);
            common.AddFunction(Content.Shared._WG.AdminObserver.WGAdminObserverKeys.WGToggleAghost); // WOLFGATE(AdminObserver): the admin ghost key works from any body
            common.AddFunction(Content.Shared._WG.MentorHelp.WGMentorHelpKeys.WGOpenMentorHelp); // WOLFGATE(MentorHelp): Mentor Help key
            common.AddFunction(Content.Shared._WG.MentorObserve.WGMentorObserveKeys.WGMentorReturn); // WOLFGATE(MentorObserve): return to body key
            common.AddFunction(ContentKeyFunctions.OpenGuidebook);

            // WOLFGATE(Xenonids) START: RMC's resist key and the xenonid input context xeno mobs use
            human.AddFunction(CMKeyFunctions.RMCResist);
            var xenonid = contexts.New("xenonid", "human");
            xenonid.AddFunction(CMKeyFunctions.CMXenoWideSwing);
            xenonid.AddFunction(CMKeyFunctions.RMCXenoRest);
            // WOLFGATE END
        }
    }
}
