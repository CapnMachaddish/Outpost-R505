using System.Linq;
using Content.Server._WG.RaceSkrell.Circle;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <summary>
    /// Sends words spoken in a Skrell's quiet circle to those in it, one by one. False if they were for another collective
    /// mind. Nothing is raised in the world, so no device or bystander takes them up, and shorthands such as "lol" stay words
    /// and make nobody laugh aloud. They stand in the admin log.
    /// </summary>
    private bool WgTrySendQuietCircle(EntityUid source, string typed)
    {
        // Text from the channel selector has no prefix and goes to the default mind.
        var text = SanitizeMessageReplaceWords(typed.Trim());
        if (!text.StartsWith(CollectiveMindPrefix))
            text = $"{CollectiveMindPrefix} {text}";

        if (!TryProccessCollectiveMindMessage(source, text, out var message, out var channel, quiet: true)
            || channel == null || channel.ID != WGSkrellCircleSystem.Channel.Id)
            return false;

        if (message.Length == 0)
            return true;

        var circles = EntityManager.System<WGSkrellCircleSystem>();
        if (!circles.CanSpeak(source))
        {
            WgRefuseSpeech(source);
            return true;
        }

        var listeners = circles.GetListeners(source);
        if (!listeners.Any(listener => listener.AttachedEntity != source))
        {
            circles.TellNobodyHears(source);
            WgRefuseSpeech(source);
            return true;
        }

        var styled = WgStyledSpeech(source, FormattedMessage.RemoveMarkupPermissive(message));
        var plain = WgUnstyled(styled);
        // The name others see them by, so a mask still hides who it is.
        var wrapped = Loc.GetString("wg-quiet-circle-wrap",
            ("name", FormattedMessage.EscapeText(Identity.Name(source, EntityManager))),
            ("message", styled));

        var names = string.Join(", ", listeners.Where(listener => listener.AttachedEntity != source).Select(listener => listener.Name));
        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Quiet circle from {ToPrettyString(source):Player} to {names}: {plain}");

        foreach (var listener in listeners)
        {
            _chatManager.ChatMessageToOne(ChatChannel.CollectiveMind, plain, wrapped, source, false, listener.Channel, channel.Color);
        }

        return true;
    }
}
