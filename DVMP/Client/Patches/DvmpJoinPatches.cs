using HarmonyLib;
using Multiplayer.API;
using Multiplayer.Networking.Data;

namespace DVMP.Patches;

public static class DvmpJoinContext
{
    public static Shared.ModSync.ServerManifest PendingManifest { get; set; }
}

[HarmonyPatch(typeof(ModCompatibilityManager), nameof(ModCompatibilityManager.ValidateClientMods))]
public static class DvmpModCompatibilityPatch
{
    [HarmonyPostfix]
    private static void Postfix(ModInfo[] clientMods, ref ModValidationResult __result)
    {
        if (DvmpJoinContext.PendingManifest == null)
            return;

        var serverModIds = new System.Collections.Generic.HashSet<string>(
            System.Linq.Enumerable.Select(DvmpJoinContext.PendingManifest.Mods, m => m.Id));

        __result.Missing = __result.Missing.FindAll(m => !serverModIds.Contains(m.Id));
        __result.Extra = __result.Extra.FindAll(m => !serverModIds.Contains(m.Id));
        __result.IsValid = __result.Missing.Count == 0;
    }
}
