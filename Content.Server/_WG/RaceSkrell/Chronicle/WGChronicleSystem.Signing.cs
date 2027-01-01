using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceSkrell.Depth;
using Content.Shared._WG.RaceSkrell.Chronicle;
using Content.Shared.Alert;
using Content.Shared.Database;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSkrell.Chronicle;

public sealed partial class WGChronicleSystem
{
    [Dependency] private WGSkrellDepthSystem _depth = default!;

    private static readonly ProtoId<AlertPrototype> SignAlert = "WGChronicleSign";
    private static readonly TimeSpan SignTime = TimeSpan.FromSeconds(30);
    private const float SignRange = 2f;

    /// <summary>
    /// How long the keeper waits after asking anyone, unless they sign. It is longer than the question stays open, and
    /// starts at the asking, so a yes that can't count looks like a no.
    /// </summary>
    private static readonly TimeSpan AskWait = TimeSpan.FromSeconds(45);

    private void OnAfterInteract(Entity<WGChronicleComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } signer || signer == args.User
            || !HasComp<HumanoidAppearanceComponent>(signer))
            return;

        args.Handled = true;
        TryAskSignature(args.User, ent, signer);
    }

    /// <summary>
    /// Asks someone to sign this round's page, and shows them what it says. Anyone can be asked, player or not: only a
    /// player can say yes.
    /// </summary>
    public bool TryAskSignature(EntityUid user, Entity<WGChronicleComponent> book, EntityUid signer)
    {
        if (GetChronicle(book.AsNullable()) is not { } chronicle || !IsKeeper(user, book, chronicle))
        {
            Tell(user, "wg-chronicle-not-yours");
            return false;
        }

        if (PageRefusal(chronicle) is { } refusal)
        {
            Tell(user, refusal);
            return false;
        }

        if (_timing.CurTime < chronicle.NextAsk)
        {
            Tell(user, "wg-chronicle-sign-wait");
            return false;
        }

        var other = ("other", (object) Identity.Entity(signer, EntityManager));
        if (!_ask.TryAsk(user, signer, SignAlert, SignTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-chronicle-sign-asked", other), user, user);
            return false;
        }

        chronicle.NextAsk = _timing.CurTime + AskWait;
        _popup.PopupEntity(Loc.GetString("wg-chronicle-sign-ask", other), user, user);
        var request = Loc.GetString("wg-chronicle-sign-request", ("other", Identity.Entity(user, EntityManager)));
        _popup.PopupEntity(request, user, signer);
        if (TryComp<ActorComponent>(signer, out var actor) && TodaysPage(chronicle) is { } page)
        {
            _chatManager.DispatchServerMessage(actor.PlayerSession,
                Loc.GetString("wg-chronicle-sign-page", ("request", request), ("text", page.Text)), true);
        }

        return true;
    }

    private void OnSignAccepted(Entity<WGChronicleKeeperComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != SignAlert || ent.Comp.Book is not { } book || !TryComp<WGChronicleComponent>(book, out var comp)
            || GetChronicle((book, comp)) is not { } chronicle || !IsKeeper(ent, (book, comp), chronicle))
            return;

        var signer = args.Asked;
        if (!TryComp<ActorComponent>(signer, out var actor) || !_interaction.InRangeUnobstructed(signer, ent.Owner, SignRange)
            || !_hands.IsHolding(ent.Owner, book) || !_blocker.CanInteract(signer, null))
        {
            Tell(signer, "wg-chronicle-sign-far");
            return;
        }

        // Only the signer hears of an earlier signature: it may be there under another name.
        var player = actor.PlayerSession.UserId;
        if (chronicle.Signers.Contains(player))
        {
            Tell(signer, "wg-chronicle-sign-already");
            return;
        }

        if (PageRefusal(chronicle) is { } refusal)
        {
            Tell(signer, refusal);
            return;
        }

        _ = Sign(ent, chronicle, signer, player);
    }

    /// <summary>
    /// Adds a name under this round's page. It is the name others see at that moment, so a disguise signs as the
    /// disguise, and the account behind it is only in the admin log.
    /// </summary>
    private async Task Sign(EntityUid keeper, WGChronicle chronicle, EntityUid signer, NetUserId user)
    {
        if (TodaysPage(chronicle) is not { } page)
            return;

        var name = WGChronicleRules.Clean(Identity.Name(signer, EntityManager), WGChronicleRules.MaxName, false);
        var names = page.Signatures.Append(name).ToList();
        var (who, whose) = (ToPrettyString(signer), ToPrettyString(keeper));
        chronicle.Saving = true;
        Refresh(chronicle);
        try
        {
            var stored = await _db.SetChronicleSignaturesAsync(page.Id, string.Join('\n', names));
            var index = chronicle.Pages.FindIndex(old => old.Id == page.Id);
            if (!stored || index < 0)
            {
                TellFailure(user, signer, "wg-chronicle-sign-gone");
                return;
            }

            chronicle.Pages[index] = new WGChroniclePage(page.Id, page.Round, page.Time, page.Text, names);
            chronicle.Signers.Add(user);
            chronicle.NextAsk = TimeSpan.Zero;
            _adminLog.Add(LogType.Chat, LogImpact.Low, $"{who:player} signed chronicle page {page.Id} of {whose:target} as {name}");
            if (!TerminatingOrDeleted(signer))
                Tell(signer, "wg-chronicle-signed-self");
            if (!TerminatingOrDeleted(keeper))
            {
                _popup.PopupEntity(Loc.GetString("wg-chronicle-signed", ("name", name)), keeper, keeper);
                _depth.Gain(keeper, WGSkrellInsight.Chronicle);
            }
        }
        catch (Exception e)
        {
            Log.Error($"Failed to save a signature on chronicle page {page.Id}: {e}");
            TellFailure(user, signer, "wg-chronicle-sign-failed");
            TellFailure(chronicle.Keeper, keeper, "wg-chronicle-sign-failed");
        }
        finally
        {
            chronicle.Saving = false;
            Refresh(chronicle);
        }
    }

    private WGChroniclePage? TodaysPage(WGChronicle chronicle)
    {
        return chronicle.Pages.FirstOrDefault(page => page.Id == chronicle.Today);
    }

    /// <summary>Why this round's page can't take another signature, or null if it can. It says nothing about the signer.</summary>
    private LocId? PageRefusal(WGChronicle chronicle)
    {
        if (chronicle.Saving)
            return "wg-chronicle-saving";

        if (TodaysPage(chronicle) is not { } page)
            return "wg-chronicle-sign-nothing";

        if (page.Signatures.Count >= WGChronicleRules.MaxSignatures)
            return "wg-chronicle-sign-full";

        return null;
    }
}
