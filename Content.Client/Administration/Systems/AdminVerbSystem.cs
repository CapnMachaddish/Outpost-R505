using Content.Shared.Administration;
using Content.Shared.Administration.Managers;
using Content.Shared.Mind.Components;
using Content.Shared.Verbs;
using Robust.Client.Console;
using Robust.Shared.Utility;

namespace Content.Client.Administration.Systems
{
    /// <summary>
    ///     Client-side admin verb system. These usually open some sort of UIs.
    /// </summary>
    sealed partial class AdminVerbSystem : EntitySystem
    {
        [Dependency] private IClientConGroupController _clientConGroupController = default!;
        [Dependency] private IClientConsoleHost _clientConsoleHost = default!;
        [Dependency] private ISharedAdminManager _admin = default!;
        [Dependency] private Content.Client._WG.PlayerPanel.WGPlayerPanelClientSystem _wgPlayerPanel = default!; // WOLFGATE(PlayerPanel)

        public override void Initialize()
        {
            SubscribeLocalEvent<GetVerbsEvent<Verb>>(AddAdminVerbs);

        }

        private void AddAdminVerbs(GetVerbsEvent<Verb> args)
        {
            // Currently this is only the ViewVariables verb, but more admin-UI related verbs can be added here.

            // WOLFGATE(PlayerPanel) START: a player's body or ghost offers the Player Panel in the first place, which has Inspect in its header
            var wgPlayer = _admin.HasAdminFlag(args.User, AdminFlags.Admin) && _wgPlayerPanel.IsPlayers(args.Target);
            if (wgPlayer)
            {
                args.Verbs.Add(new VvVerb()
                {
                    Text = Loc.GetString("wg-player-panel-verb"),
                    Icon = new SpriteSpecifier.Texture(new ("/Textures/Interface/character.svg.192dpi.png")),
                    Act = () => _wgPlayerPanel.Open(args.Target),
                    ClientExclusive = true,
                });
            }
            // Inspect opens the player's own body, so a ghost, a body they left or one they only visit keeps View Variables beside the panel.
            var wgInspects = wgPlayer && !HasComp<Content.Shared.Ghost.GhostComponent>(args.Target)
                && TryComp<MindContainerComponent>(args.Target, out var wgMind) && wgMind.HasMind
                && !_wgPlayerPanel.IsVisited(args.Target);
            // WOLFGATE END

            // View variables verbs
            if (!wgInspects && _clientConGroupController.CanViewVar()) // WOLFGATE(PlayerPanel)
            {
                var verb = new VvVerb()
                {
                    Text = Loc.GetString("wg-inspector-verb"), // WOLFGATE(Inspector): was view-variables
                    Icon = new SpriteSpecifier.Texture(new ("/Textures/Interface/VerbIcons/vv.svg.192dpi.png")),
                    Act = () => _clientConsoleHost.ExecuteCommand($"inspect {GetNetEntity(args.Target)}"), // WOLFGATE(Inspector): was vv
                    ClientExclusive = true // opening VV window is client-side. Don't ask server to run this verb.
                };
                args.Verbs.Add(verb);
            }

            if (!_admin.IsAdmin(args.User))
                return;

            if (_admin.HasAdminFlag(args.User, AdminFlags.Admin))
                args.ExtraCategories.Add(VerbCategory.Admin);

            if (_admin.HasAdminFlag(args.User, AdminFlags.Fun) && HasComp<MindContainerComponent>(args.Target))
                args.ExtraCategories.Add(VerbCategory.Antag);

            if (_admin.HasAdminFlag(args.User, AdminFlags.Debug))
                args.ExtraCategories.Add(VerbCategory.Debug);

            if (_admin.HasAdminFlag(args.User, AdminFlags.Fun))
                args.ExtraCategories.Add(VerbCategory.Smite);

            if (_admin.HasAdminFlag(args.User, AdminFlags.Admin))
                args.ExtraCategories.Add(VerbCategory.Tricks);
        }
    }
}
