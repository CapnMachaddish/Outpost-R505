using Content.Server.GameTicking;

namespace Content.Server._WG.SideServer;

/// <summary>Tells <see cref="WGSideServerManager"/> when a lobby opens: the kind of money is read then and kept for the round.</summary>
public sealed partial class WGSideServerSystem : EntitySystem
{
    [Dependency] private WGSideServerManager _side = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
    }

    private void OnRunLevel(GameRunLevelChangedEvent ev)
    {
        if (ev.New == GameRunLevel.PreRoundLobby)
            _side.NewRound();
    }
}
