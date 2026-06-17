using DV.Logic.Job;
using HarmonyLib;
using Multiplayer.Components.Networking;
using Multiplayer.Components.Networking.World;

namespace Multiplayer.Patches.Jobs;

[HarmonyPatch(typeof(Station), nameof(Station.AddJobToStation))]
public static class Station_AddJobToStation_Patch
{
    private static bool Prefix(Station __instance, Job job)
    {
        if (!NetworkLifecycle.Instance.IsHost())
            return true;

        if (NetworkedStationController.GetFromStationId(__instance.ID, out NetworkedStationController netStationController))
            netStationController.AddJob(job);
        else
            Multiplayer.LogDebug(() => $"Station.AddJobToStation() networked station not ready for {__instance.ID}, job {job.ID} will register after init");

        return true;
    }
}
