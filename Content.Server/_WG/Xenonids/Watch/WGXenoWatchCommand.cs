using Content.Shared._WG.Xenonids;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.IoC;

namespace Content.Server._WG.Xenonids.Watch;

/// <summary>Uses the normal hive and queen checks for links in hivemind chat.</summary>
[AnyCommand]
public sealed class WGXenoWatchCommand : IConsoleCommand
{
    public string Command => "wg_xeno_watch";
    public string Description => Loc.GetString("wg-xeno-watch-chat-link-tooltip");
    public string Help => Description;

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var ent = IoCManager.Resolve<IEntityManager>();
        if (shell.Player?.AttachedEntity is not { } watcher || !ent.HasComponent<XenoComponent>(watcher) ||
            args.Length != 1 || !int.TryParse(args[0], out var id) ||
            !ent.TryGetEntity(new NetEntity(id), out var target) || !ent.HasComponent<XenoComponent>(target))
            return;

        ent.System<XenoWatchSystem>().Watch(watcher, target.Value);
    }
}
