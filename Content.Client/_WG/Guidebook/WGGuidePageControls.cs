using Content.Client.Guidebook.Controls;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Guidebook;

/// <summary>Frees what a parsed guide page holds outside the UI tree.</summary>
public static class WGGuidePageControls
{
    /// <summary>
    /// Queues the entities spawned by the item cards under a control for deletion. Call it before dropping a parsed
    /// page: taking the cards out of the tree leaves their entities behind.
    /// </summary>
    public static void DeleteEmbeddedEntities(Control root, IEntityManager entMan)
    {
        foreach (var child in root.Children)
        {
            if (child is GuideEntityEmbed embed)
            {
                if (embed.Sprite is { } sprite)
                    entMan.QueueDeleteEntity(sprite.Owner);
            }
            else
            {
                DeleteEmbeddedEntities(child, entMan);
            }
        }
    }
}
