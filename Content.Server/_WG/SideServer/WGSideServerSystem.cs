using Content.Server._WG.Dials;
using Content.Server.GameTicking;

namespace Content.Server._WG.SideServer;

/// <summary>
/// Tells <see cref="WGSideServerManager"/> when a lobby opens, as the kind of money is read then and kept for the round, and
/// when what staff have set is in force.
/// </summary>
public sealed partial class WGSideServerSystem : EntitySystem
{
    [Dependency] private WGSideServerManager _side = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
        SubscribeLocalEvent<WGDialsLoadedEvent>(OnDialsLoaded);
    }

    private void OnDialsLoaded(ref WGDialsLoadedEvent ev) => _side.SettingsLoaded();

    private void OnRunLevel(GameRunLevelChangedEvent ev)
    {
        if (ev.New == GameRunLevel.PreRoundLobby)
            _side.NewRound();
    }
}
