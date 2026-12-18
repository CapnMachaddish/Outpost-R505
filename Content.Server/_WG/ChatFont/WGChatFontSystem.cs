using Content.Shared._Shitmed.Humanoid.Events;
using Content.Server._WG.ChatFormatting;
using Content.Shared._WG.ChatFont;
using Content.Shared._WG.ChatFormatting;
using Content.Shared.Cloning;
using Content.Shared.Speech;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.ChatFont;

/// <summary>
/// Gives a character the chat font and voice colour picked in their profile; chat, radio and telephone wraps read them.
/// </summary>
public sealed partial class WGChatFontSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpeechComponent, ProfileLoadFinishedEvent>(OnProfileLoadFinished);
        SubscribeLocalEvent<WGChatFontComponent, CloningEvent>(OnFontCloning);
        SubscribeLocalEvent<WGVoiceColorComponent, CloningEvent>(OnVoiceColorCloning);
    }

    private void OnProfileLoadFinished(Entity<SpeechComponent> ent, ref ProfileLoadFinishedEvent args)
    {
        if (args.Profile == null)
            return;

        var scale = _proto.TryIndex(args.Profile.ChatFont, out var picked) ? picked.SizeScale : 1f;
        SetFont(ent, WGChatFontRules.ClientFont(args.Profile.ChatFont, _proto), scale);

        var colors = WGVoiceColor.Read(args.Profile.VoiceColor);
        if (colors.Length == 0)
            RemComp<WGVoiceColorComponent>(ent);
        else
            EnsureComp<WGVoiceColorComponent>(ent).Colors = colors;
    }

    /// <summary>A clone speaks in the font of the one it was cloned from.</summary>
    private void OnFontCloning(Entity<WGChatFontComponent> ent, ref CloningEvent args)
    {
        SetFont(args.Target, ent.Comp.Font, ent.Comp.SizeScale);
    }

    /// <summary>A clone speaks in the colours of the one it was cloned from.</summary>
    private void OnVoiceColorCloning(Entity<WGVoiceColorComponent> ent, ref CloningEvent args)
    {
        EnsureComp<WGVoiceColorComponent>(args.Target).Colors = ent.Comp.Colors;
    }

    /// <summary>Draws the entity's speech in the client font at a scaled size, or in the speech verb's own when null.</summary>
    public void SetFont(EntityUid uid, string? font, float sizeScale = 1f)
    {
        if (font == null)
        {
            RemComp<WGChatFontComponent>(uid);
            return;
        }

        var comp = EnsureComp<WGChatFontComponent>(uid);
        comp.Font = font;
        comp.SizeScale = sizeScale;
        Dirty(uid, comp);
    }

    /// <summary>The font the entity's speech is drawn in, or null for the speech verb's own.</summary>
    public string? GetFont(EntityUid uid)
    {
        return CompOrNull<WGChatFontComponent>(uid)?.Font;
    }
}
