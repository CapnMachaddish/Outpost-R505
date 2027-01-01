using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared._WG.SafetyDepositBox.Events;
using Content.Shared.Database;
using Robust.Shared.Player;

namespace Content.Server._WG.SafetyDepositBox;

/// <summary>Lets an owner name a stored box at the console. A box that is out is named with a hand labeler.</summary>
public sealed partial class SafetyDepositBoxSystem
{
    private async void OnRename(EntityUid uid, SafetyDepositConsoleComponent component, SafetyDepositRenameMessage args)
    {
        if (args.Actor is not { Valid: true } player || !TryComp<ActorComponent>(player, out var actor)
            || Refused((uid, component), player))
            return;

        var userId = actor.PlayerSession.UserId;
        if (!_prefsManager.TryGetCachedPreferences(userId, out var prefs))
            return;

        if (!_pendingBoxes.Add(args.BoxId))
        {
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-box-busy"));
            return;
        }

        try
        {
            var written = args.Name is { } text ? WGWrittenTextEvent.Apply(EntityManager, player, text) : null;
            await RenameBoxAsync((uid, component), player, userId.UserId, prefs.SelectedCharacterIndex, args.BoxId, CleanName(written));
        }
        catch (Exception ex)
        {
            Log.Error($"Failed to rename safety deposit box {args.BoxId}: {ex}");
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-transaction-failed"));
        }
        finally
        {
            _pendingBoxes.Remove(args.BoxId);
        }
    }

    private async Task RenameBoxAsync(
        Entity<SafetyDepositConsoleComponent> console,
        EntityUid player,
        Guid userId,
        int characterIndex,
        Guid boxId,
        string? name)
    {
        var box = await _dbManager.GetSafetyDepositBox(boxId);
        var error = box switch
        {
            null => "safety-deposit-console-error-box-not-found",
            _ when box.OwnerUserId != userId || box.CharacterIndex != characterIndex => "safety-deposit-console-error-not-owner",
            { LastWithdrawn: not null } => "safety-deposit-console-error-already-withdrawn",
            _ => null,
        };

        if (error != null)
        {
            ConsolePopup(player, Loc.GetString(error));
            PlayDenySound(console);
            return;
        }

        if (box!.Nickname == name)
            return;

        await _dbManager.UpdateSafetyDepositBoxNickname(boxId, name);

        _adminLogger.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(player):actor} renamed safety deposit box {boxId} from \"{box.Nickname}\" to \"{name}\"");

        Changed(console, player);
    }

    /// <summary>A name as it is stored: one line, no longer than allowed, or null for the default name.</summary>
    private static string? CleanName(string? name)
    {
        if (name == null)
            return null;

        var clean = string.Concat(name.Where(c => !char.IsControl(c))).Trim();
        if (clean.Length > SafetyDepositRenameMessage.MaxLength)
            clean = clean[..SafetyDepositRenameMessage.MaxLength].TrimEnd();

        return clean.Length == 0 ? null : clean;
    }

    /// <summary>A label's text as it was written, without the escaping a label adds to it.</summary>
    private static string? Unlabel(string? label)
    {
        if (label == null || !label.Contains('\\'))
            return label;

        var text = new StringBuilder(label.Length);
        for (var i = 0; i < label.Length; i++)
        {
            if (label[i] == '\\' && i + 1 < label.Length && label[i + 1] is '\\' or '[')
                i++;

            text.Append(label[i]);
        }

        return text.ToString();
    }
}
