using Newtonsoft.Json;

namespace DVMP.Shared.ModSync;

public sealed class ModManifestEntry
{
    [JsonProperty("id")]
    public string Id { get; set; } = string.Empty;

    [JsonProperty("version")]
    public string Version { get; set; } = string.Empty;

    [JsonProperty("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonProperty("sha256")]
    public string Sha256 { get; set; } = string.Empty;

    [JsonProperty("size")]
    public long Size { get; set; }

    [JsonProperty("fileName")]
    public string FileName { get; set; } = string.Empty;

    [JsonProperty("required")]
    public bool Required { get; set; } = true;

    [JsonProperty("url")]
    public string Url { get; set; } = string.Empty;
}
