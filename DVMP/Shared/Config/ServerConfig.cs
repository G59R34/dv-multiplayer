using DVMP.Shared.Protocol;
using Newtonsoft.Json;
using System.Collections.Generic;

namespace DVMP.Shared.Config;

public sealed class ServerConfig
{
    [JsonProperty("serverName")]
    public string ServerName { get; set; } = "DVMP Universal Server";

    [JsonProperty("serverId")]
    public string ServerId { get; set; } = System.Guid.NewGuid().ToString("N");

    [JsonProperty("password")]
    public string Password { get; set; } = string.Empty;

    [JsonProperty("gamePort")]
    public int GamePort { get; set; } = DvmpConstants.DefaultGamePort;

    [JsonProperty("httpPort")]
    public int HttpPort { get; set; } = DvmpConstants.DefaultHttpPort;

    [JsonProperty("maxPlayers")]
    public int MaxPlayers { get; set; } = 8;

    [JsonProperty("gameVersion")]
    public string GameVersion { get; set; } = "99.7";

    [JsonProperty("multiplayerVersion")]
    public string MultiplayerVersion { get; set; } = "0.1.14.0";

    [JsonProperty("modsDirectory")]
    public string ModsDirectory { get; set; } = "Mods";

    [JsonProperty("manifestPath")]
    public string ManifestPath { get; set; } = "manifest.json";

    [JsonProperty("serverDetails")]
    public string ServerDetails { get; set; } = "DVMP Universal dedicated server";

    [JsonProperty("autoLaunchGameHost")]
    public bool AutoLaunchGameHost { get; set; }

    [JsonProperty("gameExecutablePath")]
    public string GameExecutablePath { get; set; } = string.Empty;

    [JsonProperty("saveGamePath")]
    public string SaveGamePath { get; set; } = string.Empty;

    [JsonProperty("publicHttpUrl")]
    public string PublicHttpUrl { get; set; } = string.Empty;

    [JsonProperty("advertiseToLobby")]
    public bool AdvertiseToLobby { get; set; } = true;

    [JsonProperty("lobbyServerAddress")]
    public string LobbyServerAddress { get; set; } = "https://dv.mineit.space";

    [JsonProperty("allowTestJoins")]
    public bool AllowTestJoins { get; set; } = true;

    [JsonProperty("extraMods")]
    public List<string> ExtraMods { get; set; } = new();
}
