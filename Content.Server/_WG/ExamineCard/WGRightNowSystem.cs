using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Popups;
using Content.Shared.Database;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.ExamineCard;

/// <summary>
/// The "right now" line: a short note on how a character looks or feels at the moment, which its player sets from a verb on
/// themselves and the examine card shows. It lives on the body, so nothing outlasts the round.
/// </summary>
public sealed partial class WGRightNowSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;

    /// <summary>The longest line, the same as the dialog takes.</summary>
    public const int MaxLength = 100;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnGetVerbs);
    }

    private void OnGetVerbs(GetVerbsEvent<Verb> args)
    {
        if (args.User != args.Target
            || !HasComp<HumanoidAppearanceComponent>(args.Target)
            || _mobState.IsDead(args.Target)
            || !TryComp<ActorComponent>(args.User, out var actor))
            return;

        var uid = args.Target;
        var session = actor.PlayerSession;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-right-now-verb"),
            Message = Loc.GetString("wg-right-now-verb-message"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/_WG/FontAwesome/Solid/comment-dots.svg.192dpi.png")),
            Act = () => _dialog.OpenDialog(session,
                Loc.GetString("wg-right-now-title"),
                Loc.GetString("wg-right-now-prompt", ("max", MaxLength)),
                (string text) =>
                {
                    // The dialog may outlast the body.
                    if (TerminatingOrDeleted(uid) || session.AttachedEntity != uid)
                        return;

                    SetLine(uid, text);
                    _popup.PopupEntity(Loc.GetString(LineFor(uid) == null ? "wg-right-now-cleared" : "wg-right-now-set"), uid, uid);
                }),
        });
    }

    /// <summary>Sets a character's line as plain text on one line; empty clears it.</summary>
    public void SetLine(EntityUid uid, string text)
    {
        text = FormattedMessage.RemoveMarkupPermissive(text).ReplaceLineEndings(" ").Trim();
        if (text.Length > MaxLength)
            text = text[..MaxLength];

        if (text.Length == 0)
        {
            RemComp<WGRightNowComponent>(uid);
            return;
        }

        EnsureComp<WGRightNowComponent>(uid).Text = text;
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(uid):player} set their right now line to: {text}");
    }

    /// <summary>The line an examiner reads, or null. The dead have none.</summary>
    public string? LineFor(EntityUid uid)
    {
        return TryComp<WGRightNowComponent>(uid, out var line) && !_mobState.IsDead(uid) ? line.Text : null;
    }
}

/// <summary>What a character looks like or feels at the moment, in its player's words. Server only.</summary>
[RegisterComponent, Access(typeof(WGRightNowSystem))]
public sealed partial class WGRightNowComponent : Component
{
    [DataField]
    public string Text = string.Empty;
}
