using LiteNetLib.Utils;
using Multiplayer.Components.MainMenu;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;

namespace Multiplayer.Networking.Data
{
    public class LobbyServerData : IServerBrowserGameDetails
    {
        private const int DefaultListPort = 7777;
        [JsonProperty("game_server_id")]
        public string id { get; set; }

        public string ipv4 { get; set; }
        public string ipv6 { get; set; }
        public int port { get; set; }

        [JsonProperty("local_ipv4", NullValueHandling = NullValueHandling.Ignore)]
        public string LocalIPv4 { get; set; }
        [JsonIgnore]
        public string LocalIPv6 { get; set; }

        [JsonProperty("server_name")]
        public string Name { get; set; }


        [JsonProperty("password_protected")]
        public bool HasPassword { get; set; }


        [JsonProperty("game_mode")]
        public int GameMode { get; set; }


        [JsonProperty("difficulty")]
        public int Difficulty { get; set; }


        [JsonProperty("time_passed")]
        public string TimePassed { get; set; }


        [JsonProperty("current_players")]
        public int CurrentPlayers { get; set; }


        [JsonProperty("max_players")]
        public int MaxPlayers { get; set; }


        [JsonProperty("required_mods")]
        public ModInfo[] RequiredMods { get; set; }


        [JsonProperty("game_version")]
        public string GameVersion { get; set; }


        [JsonProperty("multiplayer_version")]
        public string MultiplayerVersion { get; set; }


        [JsonProperty("server_info")]
        public string ServerDetails { get; set; }

        [JsonIgnore]
        public int Ping { get; set; } = -1;
        [JsonIgnore]
        public ServerVisibility Visibility { get; set; } = ServerVisibility.Public;
        [JsonIgnore]
        public int LastSeen { get; set; } = int.MaxValue;


        public void Dispose() { }

        /// <summary>
        /// Parses a single entry from the public HTTP lobby list without failing on mod metadata.
        /// </summary>
        public static LobbyServerData FromLobbyListEntry(JToken entry)
        {
            if (entry is not JObject obj)
                return null;

            var server = new LobbyServerData
            {
                id = obj.Value<string>("game_server_id"),
                ipv4 = obj.Value<string>("ipv4"),
                ipv6 = obj.Value<string>("ipv6"),
                port = obj.Value<int?>("port") ?? DefaultListPort,
                LocalIPv4 = obj.Value<string>("local_ipv4"),
                Name = obj.Value<string>("server_name"),
                HasPassword = obj.Value<bool?>("password_protected") ?? false,
                GameMode = obj.Value<int?>("game_mode") ?? 0,
                Difficulty = obj.Value<int?>("difficulty") ?? 0,
                TimePassed = obj.Value<string>("time_passed"),
                CurrentPlayers = obj.Value<int?>("current_players") ?? 0,
                MaxPlayers = obj.Value<int?>("max_players") ?? 8,
                GameVersion = obj.Value<string>("game_version"),
                MultiplayerVersion = obj.Value<string>("multiplayer_version"),
                ServerDetails = obj.Value<string>("server_info"),
            };

            JToken modsToken = obj["required_mods"];
            if (modsToken != null)
            {
                if (modsToken.Type == JTokenType.String)
                    server.RequiredMods = ModInfo.DeserializeRequiredMods(modsToken.Value<string>());
                else if (modsToken.Type == JTokenType.Array)
                    server.RequiredMods = ParseRequiredModsArray(modsToken);
            }

            if (server.port < 1024 || server.port > 49151)
                server.port = DefaultListPort;

            if (string.IsNullOrEmpty(server.id) && !string.IsNullOrEmpty(server.ipv4))
                server.id = $"{server.ipv4}:{server.port}";

            return string.IsNullOrEmpty(server.id) ? null : server;
        }

        private static ModInfo[] ParseRequiredModsArray(JToken modsToken)
        {
            var mods = new List<ModInfo>();
            foreach (JToken modToken in modsToken)
            {
                if (modToken is not JObject mod)
                    continue;

                string id = mod.Value<string>("Id") ?? mod.Value<string>("id") ?? string.Empty;
                string version = mod.Value<string>("Version") ?? mod.Value<string>("version") ?? string.Empty;
                string url = mod.Value<string>("Url") ?? mod.Value<string>("url") ?? string.Empty;
                if (!string.IsNullOrEmpty(id))
                    mods.Add(new ModInfo(id, version, url));
            }

            return mods.ToArray();
        }

        public static int GetDifficultyFromString(string difficulty)
        {
            int diff = 0;

            switch (difficulty)
            {
                case "Standard":
                    diff = 0;
                    break;
                case "Comfort":
                    diff = 1;
                    break;
                case "Realistic":
                    diff = 2;
                    break;
                default:
                    diff = 3;
                    break;
            }
            return diff;
        }

        public static string GetDifficultyFromInt(int difficulty)
        {
            string diff = "Standard";

            switch (difficulty)
            {
                case 0:
                    diff = "Standard";
                    break;
                case 1:
                    diff = "Comfort";
                    break;
                case 2:
                    diff = "Realistic";
                    break;
                default:
                    diff = "Custom";
                    break;
            }
            return diff;
        }

        public static int GetGameModeFromString(string difficulty)
        {
            int diff = 0;

            switch (difficulty)
            {
                case "Career":
                    diff = 0;
                    break;
                case "Sandbox":
                    diff = 1;
                    break;
                case "Scenario":
                    diff = 2;
                    break;
            }
            return diff;
        }

        public static string GetGameModeFromInt(int difficulty)
        {
            string diff = "Career";

            switch (difficulty)
            {
                case 0:
                    diff = "Career";
                    break;
                case 1:
                    diff = "Sandbox";
                    break;
                case 2:
                    diff = "Scenario";
                    break;
            }
            return diff;
        }

        public static void Serialize(NetDataWriter writer, LobbyServerData data)
        {
            // Data available flag
            writer.Put(data != null);

            if (data != null)
                writer.Put(new NetSerializer().Serialize(data));
        }

        public static LobbyServerData Deserialize(NetDataReader reader)
        {
            // Check data available flag
            if (reader.GetBool())
                return new NetSerializer().Deserialize<LobbyServerData>(reader);
            else
                return null;
        }
    }
}
