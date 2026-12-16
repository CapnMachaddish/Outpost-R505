using Content.Client._WG.FontAwesome;
using Robust.Shared.Utility;

namespace Content.Client._WG.PdaUi;

/// <summary>
/// Unified PDA program icons, keyed by the program's localisation id.
/// The set comes from the shared Font Awesome icons, the font /tg/station's TGUI uses; programs without an
/// entry fall back to the icon on their <see cref="Content.Shared.CartridgeLoader.CartridgeComponent"/>.
/// </summary>
public static class PdaProgramIcons
{
    private static readonly Dictionary<string, SpriteSpecifier> Icons = new()
    {
        ["notekeeper-program-name"] = WGFontAwesome.Sprite("note-sticky"),
        ["news-read-program-name"] = WGFontAwesome.Sprite("newspaper"),
        ["crew-manifest-program-name"] = WGFontAwesome.Sprite("users"),
        ["net-probe-program-name"] = WGFontAwesome.Sprite("network-wired"),
        ["log-probe-program-name"] = WGFontAwesome.Sprite("clipboard-list"),
        ["wanted-list-program-name"] = WGFontAwesome.Sprite("magnifying-glass"),
        ["med-tek-program-name"] = WGFontAwesome.Sprite("stethoscope"),
        ["astro-nav-program-name"] = WGFontAwesome.Sprite("compass"),
        ["nano-chat-program-name"] = WGFontAwesome.Sprite("comment"),
        ["wg-bench-program-name"] = WGFontAwesome.Sprite("gavel"),
        ["wg-gamehub-program-name"] = WGFontAwesome.Sprite("gamepad"),
        ["wg-art-app-program-name"] = WGFontAwesome.Sprite("palette"),
        ["wg-contract-program-name"] = WGFontAwesome.Sprite("scroll"),
        ["wg-market-program-name"] = WGFontAwesome.Sprite("store"),
        ["wg-lattice-status-program-name"] = WGFontAwesome.Sprite("tower-broadcast"),
        ["wg-judgeline-program-name"] = WGFontAwesome.Sprite("scale-balanced"),
        ["mail-metrics-program-name"] = WGFontAwesome.Sprite("envelope"),
        ["ledger-program-name"] = WGFontAwesome.Sprite("coins"),
        ["appraisal-program-name"] = WGFontAwesome.Sprite("tag"),
        ["bounty-contracts-program-name"] = WGFontAwesome.Sprite("file-signature"),
        ["pda-store-program-name"] = WGFontAwesome.Sprite("store"),
    };

    /// <summary>Icon for the given program loc id, or null to use the cartridge's own icon.</summary>
    public static SpriteSpecifier? Get(string programName)
    {
        return Icons.GetValueOrDefault(programName);
    }
}
