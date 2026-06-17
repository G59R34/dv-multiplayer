using DVMP.Shared.Config;
using DVMP.Shared.ModSync;
using Newtonsoft.Json;
using System.IO.Compression;

namespace DVMP.Server.Services;

public sealed class ModRepository
{
    private readonly ServerConfig _config;
    private readonly string _rootDirectory;

    public ModRepository(ServerConfig config, string rootDirectory)
    {
        _config = config;
        _rootDirectory = rootDirectory;
    }

    public string ModsDirectory => Path.GetFullPath(Path.Combine(_rootDirectory, _config.ModsDirectory));

    public ServerManifest LoadOrBuildManifest(int currentPlayers)
    {
        string manifestPath = Path.Combine(_rootDirectory, _config.ManifestPath);
        ServerManifest manifest;

        if (File.Exists(manifestPath))
        {
            manifest = JsonConvert.DeserializeObject<ServerManifest>(File.ReadAllText(manifestPath))
                       ?? new ServerManifest();
        }
        else
        {
            manifest = new ServerManifest();
        }

        manifest.ServerId = string.IsNullOrWhiteSpace(_config.ServerId)
            ? manifest.ServerId
            : _config.ServerId;
        manifest.ServerName = _config.ServerName;
        manifest.GameVersion = _config.GameVersion;
        manifest.MultiplayerVersion = _config.MultiplayerVersion;
        manifest.GamePort = _config.GamePort;
        manifest.HttpPort = _config.HttpPort;
        manifest.PasswordProtected = !string.IsNullOrEmpty(_config.Password);
        manifest.MaxPlayers = _config.MaxPlayers;
        manifest.CurrentPlayers = currentPlayers;
        manifest.ServerDetails = _config.ServerDetails;
        manifest.Mods = ScanModsDirectory();

        return manifest;
    }

    public List<ModManifestEntry> ScanModsDirectory()
    {
        var entries = new List<ModManifestEntry>();
        if (!Directory.Exists(ModsDirectory))
            Directory.CreateDirectory(ModsDirectory);

        foreach (string file in Directory.EnumerateFiles(ModsDirectory, "*.zip", SearchOption.TopDirectoryOnly))
        {
            string fileName = Path.GetFileName(file);
            string id = Path.GetFileNameWithoutExtension(fileName);
            var info = new FileInfo(file);

            entries.Add(new ModManifestEntry
            {
                Id = id,
                Version = ReadVersionFromZip(file) ?? "1.0.0",
                DisplayName = id,
                FileName = fileName,
                Sha256 = FileHashUtil.ComputeSha256(file),
                Size = info.Length,
                Required = true,
                Url = $"/api/mods/{Uri.EscapeDataString(id)}/download"
            });
        }

        return entries.OrderBy(m => m.Id, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public string? ResolveModFile(string modId)
    {
        string path = Path.Combine(ModsDirectory, modId + ".zip");
        return File.Exists(path) ? path : null;
    }

    public void SaveManifest(ServerManifest manifest)
    {
        string manifestPath = Path.Combine(_rootDirectory, _config.ManifestPath);
        File.WriteAllText(manifestPath, JsonConvert.SerializeObject(manifest, Formatting.Indented));
    }

    private static string? ReadVersionFromZip(string zipPath)
    {
        try
        {
            using ZipArchive archive = ZipFile.OpenRead(zipPath);
            ZipArchiveEntry? infoEntry = archive.GetEntry("info.json");
            if (infoEntry == null)
                return null;

            using StreamReader reader = new(infoEntry.Open());
            string json = reader.ReadToEnd();
            dynamic? info = JsonConvert.DeserializeObject(json);
            return info?.Version?.ToString();
        }
        catch
        {
            return null;
        }
    }
}
