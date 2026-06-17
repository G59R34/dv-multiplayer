using UnityEngine;
using UnityModManagerNet;

namespace DVMP;

public static class DVMPMod
{
    public static UnityModManager.ModEntry ModEntry { get; private set; }
    public static Settings Settings { get; private set; }
    public const string Version = "1.0.0";

    public static bool Load(UnityModManager.ModEntry modEntry)
    {
        ModEntry = modEntry;
        Settings = Settings.Load(modEntry);

        HarmonyHelper.ApplyPatches(modEntry);
        DvmpLocale.Load(modEntry.Path);

        modEntry.OnGUI = OnGUI;
        modEntry.OnSaveGUI = entry => UnityModManager.ModSettings.Save(Settings, entry);
        modEntry.OnToggle = OnToggle;

        Log("DVMP Universal loaded — requires Multiplayer mod");
        return true;
    }

    private static bool OnToggle(UnityModManager.ModEntry entry, bool value) => true;

    private static void OnGUI(UnityModManager.ModEntry entry)
    {
        GUILayout.Label("DVMP Universal Settings");
        Settings.LastServerAddress = GUILayout.TextField(Settings.LastServerAddress ?? string.Empty);
        Settings.AutoSyncMods = GUILayout.Toggle(Settings.AutoSyncMods, "Auto-sync mods before join");
        Settings.ShowUniversalInMainMenu = GUILayout.Toggle(Settings.ShowUniversalInMainMenu, "Show Universal menu entry");
    }
    public static void Log(object msg) => ModEntry?.Logger.Log(msg?.ToString());
    public static void LogWarning(object msg) => ModEntry?.Logger.Warning(msg?.ToString());
    public static void LogError(object msg) => ModEntry?.Logger.Error(msg?.ToString());
}
