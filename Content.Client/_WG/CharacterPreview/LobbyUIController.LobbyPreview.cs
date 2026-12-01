using Content.Shared._WG.CharacterPreview;

namespace Content.Client.Lobby;

public sealed partial class LobbyUIController
{
    /// <summary>Whether the lobby preview wears job clothes, from its toggle under the preview.</summary>
    private bool WGLobbyPreviewClothes => _configurationManager.GetCVar(CharacterPreviewCVars.LobbyClothes);

    /// <summary>Rebuilds the lobby's character preview, as after a preview toggle changes.</summary>
    public void WGRefreshLobbyPreview() => RefreshLobbyPreview();
}
