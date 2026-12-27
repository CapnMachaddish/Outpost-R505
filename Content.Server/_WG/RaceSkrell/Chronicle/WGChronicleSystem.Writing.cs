using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.RaceSkrell.Chronicle;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Paper;
using Robust.Shared.Audio;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.RaceSkrell.Chronicle;

public sealed partial class WGChronicleSystem
{
    private static readonly TimeSpan ReadingWait = TimeSpan.FromSeconds(15);
    private static readonly SoundSpecifier WriteSound =
        new SoundCollectionSpecifier("PaperScribbles", AudioParams.Default.WithVariation(0.1f));

    private void OnWrite(Entity<WGChronicleComponent> ent, ref WGChronicleWriteMessage args)
    {
        // The writer's window waits for an answer before it can be typed in again.
        if (!TryWrite(args.Actor, ent, args.Text))
            _ui.ServerSendUiMessage(ent.Owner, WGChronicleUiKey.Key, MakePages(ent), args.Actor);
    }

    /// <summary>
    /// Writes this round's page, or says why not. The text passes what written text always passes and is logged like
    /// paper. It counts as written once the database has it.
    /// </summary>
    public bool TryWrite(EntityUid writer, Entity<WGChronicleComponent> book, string text)
    {
        if (GetChronicle(book.AsNullable()) is not { } chronicle || !IsKeeper(writer, book, chronicle))
        {
            Tell(writer, "wg-chronicle-not-yours");
            return false;
        }

        if (chronicle.Written || chronicle.Saving)
        {
            Tell(writer, chronicle.Written ? "wg-chronicle-written" : "wg-chronicle-saving");
            return false;
        }

        if (text.Trim().Length > WGChronicleRules.MaxText)
        {
            Tell(writer, "wg-chronicle-too-long");
            return false;
        }

        var attempt = new PaperWriteAttemptEvent(book);
        RaiseLocalEvent(writer, ref attempt);
        if (attempt.Cancelled)
        {
            if (attempt.FailReason is { } reason)
                _popup.PopupEntity(Loc.GetString(reason), writer, writer);
            return false;
        }

        text = WGChronicleRules.Clean(WGWrittenTextEvent.Apply(EntityManager, writer, text), WGChronicleRules.MaxText, true);
        if (text.Length == 0)
        {
            Tell(writer, "wg-chronicle-empty");
            return false;
        }

        _ = Write(writer, book, chronicle, text);
        return true;
    }

    private async Task Write(EntityUid writer, Entity<WGChronicleComponent> book, WGChronicle chronicle, string text)
    {
        var who = ToPrettyString(writer);
        var what = ToPrettyString(book.Owner);
        chronicle.Saving = true;
        UpdateUi(book);

        var entry = new WolfgateChronicleEntry
        {
            ProfileId = chronicle.ProfileId,
            RoundId = _ticker.RoundId,
            Time = DateTime.UtcNow,
            Text = text,
        };
        try
        {
            if (await _db.AddChronicleEntryAsync(entry, WGChronicleRules.MaxEntries) is { } id)
            {
                chronicle.Pages.Insert(0, new WGChroniclePage(id, entry.RoundId, entry.Time, text, new List<string>()));
                chronicle.Today = id;
                if (chronicle.Pages.Count > WGChronicleRules.MaxEntries)
                    chronicle.Pages.RemoveRange(WGChronicleRules.MaxEntries, chronicle.Pages.Count - WGChronicleRules.MaxEntries);

                _adminLog.Add(LogType.Chat, LogImpact.Low, $"{who:player} has written on {what:entity} the following text as page {id}: {text}");
                if (!TerminatingOrDeleted(book))
                    _audio.PlayPvs(WriteSound, book);
            }
            else
            {
                // An earlier save reached the database after all, though its answer was lost.
                await Reload(writer, chronicle, entry.RoundId, text);
            }

            chronicle.Written = true;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to save a chronicle page of {who}: {e}");
            TellFailure(chronicle.Keeper, writer, "wg-chronicle-save-failed");
        }
        finally
        {
            chronicle.Saving = false;
            Refresh(chronicle);
        }
    }

    /// <summary>
    /// Takes over what the database has when it already holds a page for this round. If that isn't the text just sent, the
    /// keeper is told and their window keeps it.
    /// </summary>
    private async Task Reload(EntityUid writer, WGChronicle chronicle, int round, string text)
    {
        var stored = await _db.GetChronicleAsync(chronicle.ProfileId);
        var today = stored.FirstOrDefault(page => page.RoundId == round);
        chronicle.Pages = ToPages(stored);
        chronicle.Today = today?.Id;
        chronicle.Refused = today?.Text != text;
        if (chronicle.Refused)
            TellFailure(chronicle.Keeper, writer, "wg-chronicle-already-stored");
    }

    private void OnReadAloud(Entity<WGChronicleComponent> ent, ref WGChronicleReadMessage args)
    {
        TryReadAloud(args.Actor, ent, args.Id);
    }

    /// <summary>Has the keeper say one of their pages out loud, as anything else they say.</summary>
    public bool TryReadAloud(EntityUid reader, Entity<WGChronicleComponent> book, int id)
    {
        if (GetChronicle(book.AsNullable()) is not { } chronicle || !IsKeeper(reader, book, chronicle)
            || !TryComp<ActorComponent>(reader, out var actor))
        {
            Tell(reader, "wg-chronicle-not-yours");
            return false;
        }

        if (chronicle.Pages.FirstOrDefault(page => page.Id == id) is not { } found)
            return false;

        if (_timing.CurTime < chronicle.NextReading)
        {
            Tell(reader, "wg-chronicle-read-wait");
            return false;
        }

        // Whatever keeps them silent says so itself.
        if (!_blocker.CanSpeak(reader))
            return false;

        // Chat may still turn it away, such as for its rate limit, and says so itself. Then there is nothing to wait for.
        _spoke = false;
        _chat.TrySendInGameICMessage(reader, found.Text, InGameICChatType.Speak, ChatTransmitRange.Normal,
            player: actor.PlayerSession, checkRadioPrefix: false);
        if (!_spoke)
            return false;

        chronicle.NextReading = _timing.CurTime + ReadingWait;
        return true;
    }

    /// <summary>Every page of every character of a player, for staff.</summary>
    public Task<List<WGStaffChroniclePage>> GetStaffPages(NetUserId user)
    {
        return _db.GetPlayerChroniclesAsync(user.UserId);
    }

    /// <summary>Takes a page out of the database and out of the book in the round. False when there is no such page.</summary>
    public async Task<bool> RemovePage(int id, string admin)
    {
        if (await _db.DeleteChronicleEntryAsync(id) is not { } removed)
            return false;

        _removed.Add(id);

        _adminLog.Add(LogType.Chat, LogImpact.Medium, $"{admin} removed chronicle page {id} of profile {removed.ProfileId}: {removed.Text}");
        if (_chronicles.TryGetValue(removed.ProfileId, out var chronicle))
        {
            chronicle.Pages.RemoveAll(page => page.Id == id);
            Refresh(chronicle);
        }

        return true;
    }
}
