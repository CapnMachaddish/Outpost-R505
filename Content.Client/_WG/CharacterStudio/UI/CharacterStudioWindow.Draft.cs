using System.Linq;
using System.Text;
using Content.Shared._WG.CustomMarkings;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;
using Robust.Shared.Utility;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Client._WG.CharacterStudio.UI;

// What is open is kept on the player's disk a few seconds after it changes, and offered again when the studio opens
// after a crash or a lost connection. Saving, discarding and closing with nothing to save clear it.
public sealed partial class CharacterStudioWindow
{
    private static readonly TimeSpan DraftDelay = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan PromptDelay = TimeSpan.FromMilliseconds(50);

    /// <summary>How many times that the player's library is waited for: five seconds in all.</summary>
    private const int MaxPromptDelays = 100;

    private bool _draftDue;

    /// <summary>The work of before, while it hasn't been taken up or thrown away.</summary>
    private StudioDraft? _draft;

    /// <summary>Whether the work of before lies in <see cref="DraftAside"/>, out of the way of what is kept now.</summary>
    private bool _draftAside;

    /// <summary>Set when the window goes without the player closing it, so that its work stays to be recovered.</summary>
    private bool _abandoned;

    private string _draftName = string.Empty;

    private StudioRecoverWindow? _recoverPrompt;

    /// <summary>Where what is open is kept.</summary>
    private ResPath DraftPath => ExportFolder / $"{_draftName}.bin";

    /// <summary>Where the work of before is put while it waits to be recovered.</summary>
    private ResPath DraftAside => ExportFolder / $"{_draftName}-before.bin";

    /// <summary>Where a draft is written, so that a crash then leaves the one before whole.</summary>
    private ResPath DraftTemp => ExportFolder / $"{_draftName}-new.bin";

    /// <summary>The work of before that can be recovered, if any.</summary>
    public StudioDraft? Recoverable => _draft;

    /// <summary>Offers the work left by a studio that was never closed.</summary>
    private void OfferDraft()
    {
        _draftName = DraftName();
        _draft = ReadDraft(DraftPath);
        if (_draft == null)
        {
            _draft = ReadDraft(DraftAside);
            _draftAside = _draft != null;
        }

        if (_draft is not { } draft)
            return;

        var prompt = new StudioRecoverWindow(draft);
        prompt.OnRecover += Recover;
        prompt.OnDiscard += DiscardDraft;
        _recoverPrompt = prompt;
        // Over the studio, which opens after this, and once what it recovers can be told from what is saved already.
        Timer.Spawn(PromptDelay, () => OpenPrompt(0), _closed.Token);

        void OpenPrompt(int tries)
        {
            if (_draft != draft)
                return;

            if (!LibrariesAreHere && tries < MaxPromptDelays)
                Timer.Spawn(PromptDelay, () => OpenPrompt(tries + 1), _closed.Token);
            else
                prompt.OpenCentered();
        }
    }

    /// <summary>Whether the server sent what the player has saved.</summary>
    private bool LibrariesAreHere => _markings.Library != null && (!BodiesEnabled || _bodies.Library != null);

    /// <summary>
    /// Each character has a draft of its own, on each server and for each account; those not saved yet share one.
    /// </summary>
    private string DraftName()
    {
        return DraftName(_net, _slot);
    }

    public static string DraftName(IClientNetManager net, int? slot)
    {
        var name = new StringBuilder("draft-");
        if (net.ServerChannel is { } channel)
        {
            foreach (var letter in $"{channel.RemoteEndPoint}-{channel.UserId.UserId}")
            {
                name.Append(char.IsAsciiLetterOrDigit(letter) ? letter : '-');
            }
        }

        name.Append('-');
        name.Append(slot?.ToString() ?? "new");
        return name.ToString();
    }

    private StudioDraft? ReadDraft(ResPath path)
    {
        try
        {
            if (!_res.UserData.Exists(path))
                return null;

            using var stream = _res.UserData.OpenRead(path);
            return stream.Length > StudioDraft.MaxBytes ? null : StudioDraft.Decode(stream.CopyToArray());
        }
        catch (Exception e)
        {
            _log.GetSawmill("wg.character_studio").Error($"Reading the draft failed: {e}");
            return null;
        }
    }

    /// <summary>Keeps what is open shortly, together with the edits made until then.</summary>
    private void ScheduleDraft()
    {
        if (_draftDue || _closed.IsCancellationRequested)
            return;

        _draftDue = true;
        Timer.Spawn(DraftDelay, KeepDraft, _closed.Token);
    }

    /// <summary>Keeps what is open on the player's disk, or clears what was kept when there is nothing to save.</summary>
    public void KeepDraft()
    {
        _draftDue = false;
        if (!HasUnsavedChanges)
        {
            ClearDraft();
            return;
        }

        try
        {
            _res.UserData.CreateDir(ExportFolder);
            var bytes = StudioDraft.Of(_doc, _character?.Name ?? string.Empty).Encode();
            using (var stream = _res.UserData.OpenWrite(DraftTemp))
            {
                stream.Write(bytes);
            }

            if (_draft != null && !_draftAside)
            {
                Replace(DraftPath, DraftAside);
                _draftAside = true;
            }

            Replace(DraftTemp, DraftPath);
            DropAside();
        }
        catch (Exception e)
        {
            _log.GetSawmill("wg.character_studio").Error($"Keeping the draft failed: {e}");
        }
    }

    private void Replace(ResPath from, ResPath to)
    {
        if (_res.UserData.Exists(to))
            _res.UserData.Delete(to);

        _res.UserData.Rename(from, to);
    }

    /// <summary>Clears what was kept of what is open. What waits to be recovered isn't this studio's to clear.</summary>
    private void ClearDraft()
    {
        if (_draft == null || _draftAside)
            DeleteDraft(DraftPath);

        DropAside();
    }

    /// <summary>Clears the work put aside, once it was recovered and what is open is safe without it.</summary>
    private void DropAside()
    {
        if (_draft != null || !_draftAside)
            return;

        _draftAside = false;
        DeleteDraft(DraftAside);
    }

    private void DeleteDraft(ResPath path)
    {
        try
        {
            if (_res.UserData.Exists(path))
                _res.UserData.Delete(path);
        }
        catch (Exception e)
        {
            _log.GetSawmill("wg.character_studio").Error($"Clearing the draft failed: {e}");
        }
    }

    /// <summary>Opens the work of before in place of what is open, as a step that can be undone.</summary>
    public void Recover()
    {
        if (_draft is not { } draft)
            return;

        _draft = null;
        _recoverPrompt?.Close();
        EndStroke();
        StopLoading();
        _hidden.Clear();
        // An entry that changed since, or that is another server's, isn't saved over.
        var entry = _bodies.Library?.FirstOrDefault(e => e.Id == draft.BodyEntry && e.Hash == draft.BodyHash);
        var known = entry != null || draft.BodyHash != null && _character?.BodyRig == draft.BodyHash;
        var markings = draft.Markings.ConvertAll(marking =>
        {
            CustomMarkingEntry? saved = null;
            foreach (var item in _markings.Library ?? Array.Empty<CustomMarkingEntry>())
            {
                if (marking.Entry is { } was && item.Id == was.Id && item.Hash == was.Hash)
                    saved = item;
            }

            // What is neither saved nor worn any more has to be saved again, if its art is here to do so.
            var there = saved != null || marking.Art == null
                        || _character?.CustomMarkings.Any(worn => worn.Hash == marking.Hash) == true;
            return marking with
            {
                Entry = saved,
                Hash = there ? marking.Hash : null,
                Art = marking.Art ?? (marking.Hash is { } hash ? ReadArt(hash) : null),
                Slot = _slot,
            };
        });
        var body = BodiesEnabled ? draft.Body : null;
        _doc.Restore(body, draft.BodyName, entry?.Name ?? (known ? draft.BodyName : string.Empty), body == null ? 0 : entry?.Id ?? 0,
            body != null && known ? draft.BodyHash : null, draft.BodyChanged, markings);
        _doc.ReadNotes(draft.Notes, false);
        _pick = StudioPick.Body;
        AfterEdit();
        DressBody();
        SetStatus(Loc.GetString("wg-character-studio-recovered"), false);
    }

    private void DiscardDraft()
    {
        _draft = null;
        DeleteDraft(_draftAside ? DraftAside : DraftPath);
        _draftAside = false;
    }

    /// <summary>The connection is gone, and with it all that saving needs: closes, leaving the work to be recovered.</summary>
    public void Abandon()
    {
        _abandoned = true;
        _closeConfirmed = true;
        Close();
    }

    /// <summary>The window closed: what was saved or thrown away isn't offered again.</summary>
    private void ShutdownDraft()
    {
        _recoverPrompt?.Close();
        if (_abandoned || !_closeConfirmed)
            KeepDraft();
        else
            ClearDraft();
    }
}
