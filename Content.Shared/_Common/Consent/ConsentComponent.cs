// SPDX-FileCopyrightText: Copyright (c) 2025 Space Wizards Federation
// SPDX-License-Identifier: MIT

using Robust.Shared.GameStates;

namespace Content.Shared._Common.Consent;

// WOLFGATE(Cyborgs): never saved with a ship; it is set again when a player takes the body, and the save failed on it
[RegisterComponent, NetworkedComponent, UnsavedComponent, AutoGenerateComponentState(true)] // WOLFGATE(Genitals): raise AfterAutoHandleState so anatomy visuals follow consent changes
public partial class ConsentComponent : Component
{
    /// <summary>
    /// Contains the consent toggles and text.
    /// It defaults to no toggles enabled.
    /// </summary>
    [DataField, AutoNetworkedField]
    public PlayerConsentSettings ConsentSettings = new();
}
