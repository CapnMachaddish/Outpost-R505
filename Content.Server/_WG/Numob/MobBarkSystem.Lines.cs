using System.Text;
using Content.Shared._WG.Voice;
using Content.Shared.Chat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Localizations;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Random;

namespace Content.Server._WG.Numob;

public sealed partial class MobBarkSystem
{
    [Dependency] private SharedHandsSystem _hands = default!;

    private const string Prefix = "numob-bark-";

    private static readonly string[] Keys = BuildKeys();

    private readonly Dictionary<(string Set, MobBarkKind Kind, string? Variant, bool Reply), (string Prefix, int Count)> _lines = new();
    private readonly Dictionary<string, List<int>> _decks = new();
    private readonly Dictionary<string, int> _last = new();

    /// <summary>The Fluent key part of every event: its name in kebab case.</summary>
    private static string[] BuildKeys()
    {
        var kinds = Enum.GetValues<MobBarkKind>();
        var keys = new string[kinds.Length];
        var key = new StringBuilder();
        foreach (var kind in kinds)
        {
            key.Clear();
            foreach (var letter in kind.ToString())
            {
                if (char.IsUpper(letter) && key.Length > 0)
                    key.Append('-');

                key.Append(char.ToLowerInvariant(letter));
            }

            keys[(int) kind] = key.ToString();
        }

        return keys;
    }

    /// <summary>
    /// The key prefix and line count of the first of the mob's sets with lines for an event. Within a set the
    /// variant's lines come before the plain ones.
    /// </summary>
    private (string Prefix, int Count)? FindLines(MobBarkComponent bark, MobBarkKind kind, string? variant, bool reply)
    {
        foreach (var set in bark.Sets)
        {
            if (variant != null)
            {
                var specific = Lines(set, kind, variant, reply);
                if (specific.Count > 0)
                    return specific;
            }

            var plain = Lines(set, kind, null, reply);
            if (plain.Count > 0)
                return plain;
        }

        return null;
    }

    /// <summary>The key prefix and line count of one pool of a set, counted once.</summary>
    private (string Prefix, int Count) Lines(string set, MobBarkKind kind, string? variant, bool reply)
    {
        if (_lines.TryGetValue((set, kind, variant, reply), out var lines))
            return lines;

        var prefix = $"{Prefix}{set}-{Keys[(int) kind]}-";
        if (variant != null)
            prefix += $"{variant}-";

        if (reply)
            prefix += "reply-";

        var count = 0;
        while (Loc.HasString($"{prefix}{count + 1}"))
        {
            count++;
        }

        return _lines[(set, kind, variant, reply)] = (prefix, count);
    }

    /// <summary>
    /// Says the next line from a shuffled deck, so no line repeats until all are used or across a reshuffle.
    /// </summary>
    private void Speak(Entity<MobBarkComponent> ent, (string Prefix, int Count) lines, int count, EntityUid? target)
    {
        if (!_decks.TryGetValue(lines.Prefix, out var deck))
            _decks[lines.Prefix] = deck = new List<int>();

        if (deck.Count == 0)
        {
            for (var i = 1; i <= lines.Count; i++)
            {
                deck.Add(i);
            }

            _random.Shuffle(deck);
            if (deck.Count > 1 && _last.TryGetValue(lines.Prefix, out var last) && deck[^1] == last)
                (deck[0], deck[^1]) = (deck[^1], deck[0]);
        }

        var number = deck[^1];
        deck.RemoveAt(deck.Count - 1);
        _last[lines.Prefix] = number;

        var name = string.Empty;
        var direction = string.Empty;
        var weapon = string.Empty;
        if (target is { } subject && Exists(subject))
        {
            name = Identity.Name(subject, EntityManager);
            weapon = WeaponName(subject);
            var own = _transform.GetMapCoordinates(ent.Owner);
            var there = _transform.GetMapCoordinates(subject);
            if (own.MapId == there.MapId && (there.Position - own.Position).LengthSquared() > 0.01f)
            {
                direction = ContentLocalizationManager.FormatDirection((there.Position - own.Position).GetDir())
                    .ToLowerInvariant();
            }
        }

        SetVoice(ent);
        _chat.TrySendInGameICMessage(ent,
            Loc.GetString($"{lines.Prefix}{number}",
                ("count", count),
                ("target", name),
                ("direction", direction),
                ("weapon", weapon)),
            InGameICChatType.Speak,
            ent.Comp.HideChat,
            ent.Comp.HideChat,
            checkRadioPrefix: false);
    }

    /// <summary>The name of the gun the entity is or holds, else of a melee weapon it holds, else empty.</summary>
    private string WeaponName(EntityUid uid)
    {
        if (HasComp<GunComponent>(uid))
            return Name(uid);

        EntityUid? melee = null;
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (HasComp<GunComponent>(held))
                return Name(held);

            if (melee == null && HasComp<MeleeWeaponComponent>(held))
                melee = held;
        }

        return melee is { } blade ? Name(blade) : string.Empty;
    }

    /// <summary>Picks the pitch of the mob's voice once, within the component's range.</summary>
    private void SetVoice(Entity<MobBarkComponent> ent)
    {
        if (ent.Comp.Voiced)
            return;

        ent.Comp.Voiced = true;
        if (ent.Comp.VoicePitchMax <= 0f || !TryComp<SpeechVoiceComponent>(ent, out var voice))
            return;

        var low = MathF.Min(ent.Comp.VoicePitchMin, ent.Comp.VoicePitchMax);
        voice.Voice.Pitch = Math.Clamp(_random.NextFloat(low, ent.Comp.VoicePitchMax), SpeechVoice.MinPitch,
            SpeechVoice.MaxPitch);
        Dirty(ent.Owner, voice);
    }
}
