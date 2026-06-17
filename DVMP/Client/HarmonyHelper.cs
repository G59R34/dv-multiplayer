using HarmonyLib;
using System.Reflection;
using UnityModManagerNet;

namespace DVMP;

internal static class HarmonyHelper
{
    public static void ApplyPatches(UnityModManager.ModEntry entry)
    {
        var harmony = new Harmony(entry.Info.Id);
        harmony.PatchAll(Assembly.GetExecutingAssembly());
        DVMPMod.Log("Harmony patches applied");
    }
}
