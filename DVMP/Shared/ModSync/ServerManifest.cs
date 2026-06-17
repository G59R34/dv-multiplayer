using Newtonsoft.Json;
using System.Collections.Generic;

namespace DVMP.Shared.ModSync;

public sealed class ServerManifest
{
    [JsonProperty("serverId")]
    public string ServerId { get; set; } = string.Empty;

    [JsonProperty("serverName")]
    public string ServerName { get; set; } = "DVMP Server";

    [JsonProperty("gameVersion")]
    public string GameVersion { get; set; } = string.Empty;

    [JsonProperty("multiplayerVersion")]
    public string MultiplayerVersion { get; set; } = string.Empty;

    [JsonProperty("dvmpVersion")]
    public string DvmpVersion { get; set; } = Protocol.DvmpConstants.ProtocolVersion;

    [JsonProperty("gamePort")]
    public int GamePort { get; set; } = Protocol.DvmpConstants.DefaultGamePort;

    [JsonProperty("httpPort")]
    public int HttpPort { get; set; } = Protocol.DvmpConstants.DefaultHttpPort;

    [JsonProperty("passwordProtected")]
    public bool PasswordProtected { get; set; }

    [JsonProperty("maxPlayers")]
    public int MaxPlayers { get; set; } = 8;

    [JsonProperty("currentPlayers")]
    public int CurrentPlayers { get; set; }

    [JsonProperty("mods")]
    public List<ModManifestEntry> Mods { get; set; } = new();

    [JsonProperty("serverDetails")]
    public string ServerDetails { get; set; } = string.Empty;
}
