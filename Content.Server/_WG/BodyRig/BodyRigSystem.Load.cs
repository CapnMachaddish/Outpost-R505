using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.BodyRig;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Server._WG.BodyRig;

// A body is at hand before its wearer spawns: those of a player's characters are read when the player connects and when
// a character is saved, and a spawn waits for one that isn't there yet (GameTicker.BodyRig). So the limbs are fitted as
// the profile loads, in Apply, and all that comes after sees the body as it is.
public sealed partial class BodyRigSystem
{
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private UserDbDataManager _userDb = default!;

    private const int MaxCached = 512;

    /// <summary>The most bytes of encoded bodies kept; past it all are read anew.</summary>
    private const long MaxCachedBytes = 64 * 1024 * 1024;

    /// <summary>How long until a body that couldn't be read is read again.</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(0.5);

    /// <summary>Encoded bodies by hash as read from the database; null where it has none to show.</summary>
    private readonly Dictionary<string, Task<byte[]?>> _data = new();

    /// <summary>The bytes read since <see cref="_data"/> was last empty.</summary>
    private long _dataBytes;

    /// <summary>Decoded bodies by hash, for fitting limbs; null where there is none to use.</summary>
    private readonly Dictionary<string, BodyRigData?> _decoded = new();

    /// <summary>Bodies blocked since the server started, which stored appearances may still have.</summary>
    private readonly HashSet<string> _blocked = new();

    /// <summary>Humanoids whose profile is loaded again once its custom body is read.</summary>
    private readonly Dictionary<EntityUid, HumanoidCharacterProfile> _awaiting = new();

    private void InitializeLoad()
    {
        SubscribeLocalEvent<HumanoidAppearanceComponent, BodyRigApplyEvent>(OnApply);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        _userDb.AddOnFinishLoad(PreloadAll);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _data.Clear();
        _dataBytes = 0;
        _awaiting.Clear();
        Trim();
    }

    private void OnApply(Entity<HumanoidAppearanceComponent> ent, ref BodyRigApplyEvent args)
    {
        Apply(ent, args.Profile, ent);
    }

    /// <summary>
    /// Makes a humanoid's limbs those of its profile's custom body, or of its species if it has none. All that gives a
    /// profile's body to a humanoid goes through here, and there is nothing to wait for after.
    /// </summary>
    /// <param name="player">Who it is made for, if anybody: their account may allow it more, and they are told if it is refused.</param>
    public void Apply(EntityUid uid, HumanoidCharacterProfile profile, HumanoidAppearanceComponent? humanoid = null, ICommonSession? player = null)
    {
        if (!Resolve(uid, ref humanoid, false))
            return;

        if (player != null)
            SetWearer(uid, player);

        _awaiting.Remove(uid);
        var hash = _humanoid.ProfileBodyRig(profile);
        BodyRigData? rig = null;
        if (hash != null && !_decoded.TryGetValue(hash, out rig))
            AwaitBody(uid, profile, hash);

        if (rig != null && !MayWear(uid, rig))
        {
            rig = null;
            if (player != null)
                _chat.DispatchServerMessage(player, Loc.GetString("wg-body-rig-raised-not-worn"));
        }

        if (hash == null || rig == null)
        {
            humanoid.BodyRig = null;
            RestoreSpecies(uid);
            return;
        }

        humanoid.BodyRig = hash;
        if (!TryComp<BodyRigLimbsComponent>(uid, out var limbs) || limbs.Hash != hash || !IsWhole((uid, limbs), rig))
            FitLimbs(uid, hash, rig);
        else
            _sizes.Fit(uid, rig);
    }

    /// <summary>
    /// Loads the profile again once its body is read. Only a humanoid that spawns without a player waiting for it gets
    /// here; until then it has its species' body.
    /// </summary>
    private async void AwaitBody(EntityUid uid, HumanoidCharacterProfile profile, string hash)
    {
        _awaiting[uid] = profile;
        bool Wanted() => !TerminatingOrDeleted(uid) && _awaiting.GetValueOrDefault(uid) == profile;

        var rig = await TryGetBody(hash, Wanted);
        if (Wanted() && _awaiting.Remove(uid) && rig != null)
            _humanoid.LoadProfile(uid, profile);
    }

    /// <summary>
    /// Fits a body made from a stored appearance to the custom body in it, and takes that off if it was blocked since.
    /// </summary>
    public void FitStored(EntityUid uid, BodyRigData? rig)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
            return;

        if (humanoid.BodyRig is not { } hash)
        {
            _sizes.Fit(uid, null);
            return;
        }

        if (rig == null || !Enabled || _blocked.Contains(hash))
            TakeOff((uid, humanoid));
        else
            FitLimbs(uid, hash, rig);
    }

    /// <summary>The custom body a humanoid is fitted to.</summary>
    public BodyRigData? BodyOf(EntityUid uid)
    {
        return CompOrNull<BodyRigLimbsComponent>(uid) is { Body: { } rig } limbs
               && CompOrNull<HumanoidAppearanceComponent>(uid)?.BodyRig == limbs.Hash
            ? rig
            : null;
    }

    /// <summary>Whether a character can spawn with its body: it has none, or that is at hand.</summary>
    public bool IsReady(HumanoidCharacterProfile profile)
    {
        return _humanoid.ProfileBodyRig(profile) is not { } hash || _decoded.ContainsKey(hash);
    }

    /// <summary>Reads the bodies of all of a player's characters.</summary>
    private void PreloadAll(ICommonSession player)
    {
        foreach (var hash in Bodies(player))
        {
            Preload(hash, player);
        }
    }

    /// <summary>Reads the body of a character that was saved.</summary>
    public void Preload(HumanoidCharacterProfile profile, ICommonSession player)
    {
        if (BodyRigRules.IsValidHash(profile.BodyRig))
            Preload(profile.BodyRig!, player);
    }

    private async void Preload(string hash, ICommonSession player)
    {
        await TryGetBody(hash, () => player.Status != SessionStatus.Disconnected);
    }

    /// <summary>The bodies of a player's characters.</summary>
    private IEnumerable<string> Bodies(ICommonSession player)
    {
        if (_preferences.GetPreferencesOrNull(player.UserId) is not { } preferences)
            yield break;

        foreach (var character in preferences.Characters.Values)
        {
            if (character is HumanoidCharacterProfile profile && BodyRigRules.IsValidHash(profile.BodyRig))
                yield return profile.BodyRig!;
        }
    }

    /// <summary>Forgets the decoded bodies that nobody has, neither in the round nor among their characters.</summary>
    private void Trim()
    {
        var used = WornBodies();
        foreach (var player in _player.Sessions)
        {
            used.UnionWith(Bodies(player));
        }

        foreach (var hash in _decoded.Keys.Where(hash => !used.Contains(hash)).ToList())
        {
            _decoded.Remove(hash);
        }
    }

    /// <summary>Has a body read anew the next time it is wanted.</summary>
    private void Forget(string hash)
    {
        _data.Remove(hash);
        _decoded.Remove(hash);
    }

    /// <summary>The encoded body for a hash, read from the database the first time.</summary>
    public Task<byte[]?> GetData(string hash)
    {
        if (_data.TryGetValue(hash, out var known))
            return known;

        if (_data.Count >= MaxCached || _dataBytes >= MaxCachedBytes)
        {
            _data.Clear();
            _dataBytes = 0;
        }

        return _data[hash] = ReadData(hash);
    }

    private async Task<byte[]?> ReadData(string hash)
    {
        // Until the task is kept, which a read that fails at once has to take back.
        await Task.Yield();
        try
        {
            var data = await _db.GetBodyRigDataAsync(hash);
            _dataBytes += data?.Length ?? 0;
            return data;
        }
        catch (Exception e)
        {
            Log.Warning($"Reading custom body {hash} threw: {e}");
            _data.Remove(hash);
            return null;
        }
    }

    /// <summary>As <see cref="GetBody"/>, for callers nothing waits for: what goes wrong is logged, and gives null.</summary>
    public async Task<BodyRigData?> TryGetBody(string hash, Func<bool> wanted)
    {
        try
        {
            return await GetBody(hash, wanted);
        }
        catch (Exception e)
        {
            Log.Error($"Getting custom body {hash} threw: {e}");
            return null;
        }
    }

    /// <summary>
    /// The decoded body for a hash, without its art, or null when there is none to use. While it can't be read it is
    /// read again, for as long as it is wanted.
    /// </summary>
    public async Task<BodyRigData?> GetBody(string hash, Func<bool>? wanted = null)
    {
        while (wanted == null || wanted())
        {
            if (_decoded.TryGetValue(hash, out var known))
                return known;

            var reading = GetData(hash);
            var data = await reading;
            var rig = await Task.Run(() => Decode(data));

            // Unless it couldn't be read, or was saved or blocked meanwhile.
            if (_data.GetValueOrDefault(hash) == reading)
            {
                if (_decoded.Count >= MaxCached)
                    Trim();

                return _decoded[hash] = rig;
            }

            await Task.Delay(RetryDelay);
        }

        return null;
    }

    private static BodyRigData? Decode(byte[]? data)
    {
        var rig = BodyRigCodec.Decode(data, BodyRigPixels.Read);
        if (rig == null || BodyRigRules.Validate(rig, BodyRigRules.Limits.Widest) != null)
            return null;

        rig.Raised = BodyRigCaps.Ordinary.IsExceededBy(rig);

        // Only clients draw it, and the art of many bodies is a lot to keep.
        BodyRigSize.Measure(rig);
        foreach (var part in rig.Parts)
        {
            part.Pixels = Array.Empty<byte>();
        }

        foreach (var part in rig.Animations.SelectMany(animation => animation.Frames).SelectMany(frame => frame.Parts))
        {
            if (part.Pixels != null)
                part.Pixels = Array.Empty<byte>();
        }

        return rig;
    }
}
