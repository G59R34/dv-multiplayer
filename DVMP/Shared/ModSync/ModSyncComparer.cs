using System;
using System.Collections.Generic;
using System.Linq;

namespace DVMP.Shared.ModSync;

public enum ModSyncAction
{
    UpToDate,
    Download,
    Update,
    RemoveOptional
}

public sealed class ModSyncPlanEntry
{
    public ModManifestEntry ManifestEntry { get; set; }
    public ModSyncAction Action { get; set; }
    public string LocalSha256 { get; set; } = string.Empty;
}

public static class ModSyncComparer
{
    public static IReadOnlyList<ModSyncPlanEntry> BuildPlan(
        ServerManifest manifest,
        IReadOnlyDictionary<string, string> localSha256ByModId)
    {
        var plan = new List<ModSyncPlanEntry>();

        foreach (ModManifestEntry entry in manifest.Mods.Where(m => m.Required))
        {
            if (!localSha256ByModId.TryGetValue(entry.Id, out string localHash))
            {
                plan.Add(new ModSyncPlanEntry { ManifestEntry = entry, Action = ModSyncAction.Download });
                continue;
            }

            if (!string.Equals(localHash, entry.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                plan.Add(new ModSyncPlanEntry
                {
                    ManifestEntry = entry,
                    Action = ModSyncAction.Update,
                    LocalSha256 = localHash
                });
            }
            else
            {
                plan.Add(new ModSyncPlanEntry
                {
                    ManifestEntry = entry,
                    Action = ModSyncAction.UpToDate,
                    LocalSha256 = localHash
                });
            }
        }

        return plan;
    }

    public static bool RequiresDownload(IReadOnlyList<ModSyncPlanEntry> plan) =>
        plan.Any(p => p.Action is ModSyncAction.Download or ModSyncAction.Update);
}
