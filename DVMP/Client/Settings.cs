using UnityModManagerNet;

namespace DVMP;

public sealed class Settings : UnityModManager.ModSettings
{
    public string LastServerAddress = string.Empty;
    public int LastHttpPort = 30800;
    public int LastGamePort = 7777;
    public bool AutoSyncMods = true;
    public bool ShowUniversalInMainMenu = true;

    public static Settings Load(UnityModManager.ModEntry entry)
    {
        return Load<Settings>(entry) ?? new Settings();
    }
}
