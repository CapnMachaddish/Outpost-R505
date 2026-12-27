using System.Threading.Tasks;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.PlayerPanel;

/// <summary>
/// A section of the Player Panel: what staff see and may do about one subject. A class derived from this is found by
/// itself, in any module, and so is the client's <c>WGPlayerPanelSectionControl</c> with the same <see cref="Id"/>.
/// The frame checks permissions, asks again before what can't be undone, writes the admin log, shows the result and
/// sends the section again. See the module's README for an example.
/// </summary>
/// <remarks>
/// One instance serves every viewer for as long as the server runs, so a section keeps nothing about a viewer or a
/// player in its fields. <c>[Dependency]</c> fields work for managers and entity systems, in a partial class.
/// </remarks>
public abstract class WGPlayerPanelSection
{
    /// <summary>Links the server's half to the client's, and names the section in the log.</summary>
    public abstract string Id { get; }

    public abstract LocId Name { get; }

    /// <summary>A Font Awesome name, for the tab.</summary>
    public abstract string Icon { get; }

    /// <summary>What a viewer needs to see the section, on top of <see cref="WGPlayerPanelIds.Base"/>.</summary>
    public abstract AdminFlags Flags { get; }

    /// <summary>
    /// The id of the section whose tab this one stands in. Its own id makes it a tab, and
    /// <see cref="WGPlayerPanelIds.Header"/> puts it under the Quick Actions.
    /// </summary>
    public virtual string Tab => Id;

    /// <summary>Lower comes first, among tabs and within one. The first tabs count in hundreds.</summary>
    public virtual int Order => 500;

    /// <summary>What has to be open. A section it doesn't fit stays listed and says what is missing.</summary>
    public virtual WGPlayerPanelWorks Works => WGPlayerPanelWorks.Round;

    /// <summary>Everything the section can do. An action that isn't listed here is refused.</summary>
    public virtual IReadOnlyList<WGPlayerPanelAction> Actions => Array.Empty<WGPlayerPanelAction>();

    /// <summary>Whether the section is sent again every two seconds while it is shown. Turn it off if building it costs something.</summary>
    public virtual bool Refreshes => true;

    /// <summary>Whether the section has anything to do with this player, such as a cyborg's modules. If not, it isn't listed.</summary>
    public virtual bool Applies(WGPlayerPanelSubject subject)
    {
        return true;
    }

    /// <summary>
    /// A rule for who may see and use the section that flags alone can't say. Asked for the list and for every action.
    /// </summary>
    public virtual bool Allows(WGPlayerPanelRequest request)
    {
        return true;
    }

    /// <summary>
    /// The slow part, such as the database. Runs when the section is opened and after one of its actions, and what it
    /// returns goes to <see cref="GetData"/> each time. Don't read the game here after an await: the body may be gone.
    /// Whether a time has passed is for GetData as well; return the time.
    /// </summary>
    public virtual Task<object?> Load(WGPlayerPanelRequest request)
    {
        return Task.FromResult<object?>(null);
    }

    /// <summary>What the section shows, or null for a section with only buttons. Runs often, so keep it cheap.</summary>
    public abstract WGPlayerPanelData? GetData(WGPlayerPanelRequest request, object? loaded);

    /// <summary>
    /// Runs an action. The frame has checked that the viewer may run it here and that the warning was read; what is in
    /// <paramref name="args"/> is still whatever the client sent.
    /// </summary>
    public virtual WGPlayerPanelResult Run(WGPlayerPanelRequest request, string action, WGPlayerPanelArgs? args)
    {
        return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-unknown"));
    }

    /// <summary><see cref="Run"/> for an action that has to wait. After an await, ask <see cref="WGPlayerPanelSystem.StillAllowed"/> before changing or showing anything.</summary>
    public virtual Task<WGPlayerPanelResult> RunAsync(WGPlayerPanelRequest request, string action, WGPlayerPanelArgs? args)
    {
        return Task.FromResult(Run(request, action, args));
    }
}

/// <summary>Something a section can do.</summary>
/// <param name="Id">Names it to the server, and in the log.</param>
/// <param name="Name">The button's label, in Title Case.</param>
/// <param name="Flags">What a viewer needs, on top of what the section needs.</param>
public sealed record WGPlayerPanelAction(string Id, LocId Name, AdminFlags Flags)
{
    /// <summary>Flags that are enough by themselves, when two kinds of staff may use the action.</summary>
    public AdminFlags Or { get; init; } = AdminFlags.None;

    /// <summary>What can't be undone, as a sentence. The button then asks for a second press.</summary>
    public LocId? Warning { get; init; }

    /// <summary>What has to be open, if that isn't the same as for the whole section.</summary>
    public WGPlayerPanelWorks? Works { get; init; }

    public LogImpact Impact { get; init; } = LogImpact.Medium;

    /// <summary>It only opens or shows something. It stays out of the player's timeline and is logged as low impact.</summary>
    public bool Quiet { get; init; }
}

/// <summary>How an action went.</summary>
/// <param name="Text">The line the viewer reads, as a sentence.</param>
/// <param name="Log">What the admin log should add, such as the old and the new value.</param>
public readonly record struct WGPlayerPanelResult(bool Done, string Text, string? Log = null)
{
    /// <summary>
    /// Something the viewer asked for with the action, for the section's client half to show. It goes to that viewer only
    /// and isn't sent again by itself.
    /// </summary>
    public WGPlayerPanelData? Data { get; init; }

    public static WGPlayerPanelResult Ok(string text, string? log = null) => new(true, text, log);

    public static WGPlayerPanelResult Fail(string text) => new(false, text);
}

/// <summary>Whom the panel is open on, read from the game anew for every request.</summary>
public sealed class WGPlayerPanelSubject
{
    public required NetUserId User { get; init; }
    public required string Username { get; init; }

    /// <summary>Null while the player is disconnected.</summary>
    public ICommonSession? Session { get; init; }

    public EntityUid? Mind { get; init; }

    /// <summary>
    /// The player's body in the round: the one their mind owns, else the one they had last. Never their ghost, and
    /// never a body that belongs to somebody else by now.
    /// </summary>
    public EntityUid? Body { get; init; }

    /// <summary>The slot of the saved character that is open; null while the panel is on the round.</summary>
    public int? Slot { get; init; }

    /// <summary>What is open, to compare with what a section works on.</summary>
    public WGPlayerPanelWorks Open =>
        WGPlayerPanelWorks.Account
        | (Slot != null ? WGPlayerPanelWorks.Saved : Body != null ? WGPlayerPanelWorks.Round : WGPlayerPanelWorks.None);
}

/// <summary>One request: who asks, with which flags, about whom.</summary>
public sealed class WGPlayerPanelRequest(ICommonSession viewer, AdminFlags flags, WGPlayerPanelSubject subject)
{
    public readonly ICommonSession Viewer = viewer;
    public readonly AdminFlags Flags = flags;
    public readonly WGPlayerPanelSubject Subject = subject;

    /// <summary>The viewer read a warning and pressed again. The frame checks it for <see cref="WGPlayerPanelAction.Warning"/>; a section with warnings of its own checks it here.</summary>
    public bool Confirmed { get; init; }

    /// <summary>When it was asked. A section compares times from <see cref="WGPlayerPanelSection.Load"/> with this in <see cref="WGPlayerPanelSection.GetData"/>, since what it loaded can be hours old.</summary>
    public DateTimeOffset Now { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>The body in the round. Only for a section or action that works on <see cref="WGPlayerPanelWorks.Round"/>.</summary>
    public EntityUid Body => Subject.Body ?? throw new InvalidOperationException("The player has no body in the round.");

    /// <summary>Whether the viewer has these flags, for a part of a section that needs more than the section.</summary>
    public bool Has(AdminFlags flags) => (Flags & flags) == flags;
}
