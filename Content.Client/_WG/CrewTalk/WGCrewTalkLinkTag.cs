using System.Diagnostics.CodeAnalysis;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.CCVar;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Client._WG.CrewTalk;

/// <summary>
/// <c>[wgcrewtalk="12"/]</c>: a link that opens the exchange with the host of crew 12, or with <c>"12:GUID"</c> the one
/// with a player asking about it. Only this client writes it, see <see cref="WGCrewTalkClientSystem"/>.
/// </summary>
public sealed partial class WGCrewTalkLinkTag : IMarkupTagHandler
{
    public const string TagName = "wgcrewtalk";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entities = default!;

    public string Name => TagName;

    /// <summary>The tag's value for an exchange.</summary>
    public static string Format(int crew, NetUserId? guest) => guest is { } user ? $"{crew}:{user.UserId}" : $"{crew}";

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!node.Value.TryGetString(out var value) || !TryParse(value, out var crew, out var guest))
            return false;

        var skin = WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle));
        var label = new Label
        {
            Text = Loc.GetString("wg-crew-talk-chat-link"),
            FontColorOverride = skin.AccentDim,
            MouseFilter = Control.MouseFilterMode.Stop,
            DefaultCursorShape = Control.CursorShape.Hand,
        };
        label.OnMouseEntered += _ => label.FontColorOverride = skin.Accent;
        label.OnMouseExited += _ => label.FontColorOverride = skin.AccentDim;
        label.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.UIClick)
                return;

            args.Handle();
            if (_entities.EntitySysManager.TryGetEntitySystem<WGCrewTalkClientSystem>(out var talks))
                talks.Open(crew, guest);
        };

        control = label;
        return true;
    }

    private static bool TryParse(string value, out int crew, out NetUserId? guest)
    {
        guest = null;
        var split = value.Split(':');
        if (!int.TryParse(split[0], out crew) || split.Length > 2)
            return false;
        if (split.Length == 1)
            return true;
        if (!Guid.TryParse(split[1], out var user))
            return false;

        guest = new NetUserId(user);
        return true;
    }
}
