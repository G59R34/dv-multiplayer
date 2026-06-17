using DVMP.Shared.ModSync;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;
using UnityModManagerNet;

namespace DVMP.ModSync;

public sealed class ModSyncManager
{
    public sealed class ProgressEvent
    {
        public string ModId { get; set; }
        public string Phase { get; set; }
        public float Normalized { get; set; }
    }

    public event Action<ProgressEvent> OnProgress;
    public event Action<bool, string> OnComplete;

    private readonly string _cacheRoot;

    public ModSyncManager()
    {
        _cacheRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DVMP", "cache");
        Directory.CreateDirectory(_cacheRoot);
    }

    public IEnumerator SyncFromServer(string host, int httpPort, ServerManifest manifest)
    {
        IReadOnlyDictionary<string, string> local = ScanLocalModHashes();
        IReadOnlyList<ModSyncPlanEntry> plan = ModSyncComparer.BuildPlan(manifest, local);

        if (!ModSyncComparer.RequiresDownload(plan))
        {
            OnComplete?.Invoke(false, null);
            yield break;
        }

        string serverCache = Path.Combine(_cacheRoot, manifest.ServerId);
        Directory.CreateDirectory(serverCache);

        int total = plan.Count(p => p.Action is ModSyncAction.Download or ModSyncAction.Update);
        int done = 0;
        bool restartRequired = false;

        foreach (ModSyncPlanEntry entry in plan)
        {
            if (entry.Action is not (ModSyncAction.Download or ModSyncAction.Update))
                continue;

            string modId = entry.ManifestEntry.Id;
            OnProgress?.Invoke(new ProgressEvent { ModId = modId, Phase = "download", Normalized = done / (float)Math.Max(1, total) });

            string zipPath = Path.Combine(serverCache, entry.ManifestEntry.FileName);
            string url = BuildDownloadUrl(host, httpPort, modId, entry.ManifestEntry.Url);

            yield return DownloadFile(url, zipPath, entry.ManifestEntry.Sha256);
            if (!File.Exists(zipPath))
            {
                OnComplete?.Invoke(true, $"Failed to download {modId}");
                yield break;
            }

            OnProgress?.Invoke(new ProgressEvent { ModId = modId, Phase = "install", Normalized = (done + 0.5f) / Math.Max(1, total) });

            if (InstallModZip(zipPath, modId))
                restartRequired = true;

            done++;
        }

        OnComplete?.Invoke(restartRequired, restartRequired ? Locale.SYNC_RESTART_KEY : Locale.SYNC_COMPLETE_KEY);
    }

    public static IReadOnlyDictionary<string, string> ScanLocalModHashes()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string modsPath = Path.Combine(Application.dataPath, "..", "Mods");
        modsPath = Path.GetFullPath(modsPath);

        if (!Directory.Exists(modsPath))
            return result;

        foreach (string modFolder in Directory.GetDirectories(modsPath))
        {
            string id = Path.GetFileName(modFolder);
            string marker = Path.Combine(modFolder, ".dvmp.sha256");
            if (File.Exists(marker))
            {
                result[id] = File.ReadAllText(marker).Trim();
                continue;
            }

            string zip = Path.Combine(modFolder, id + ".zip");
            if (File.Exists(zip))
                result[id] = FileHashUtil.ComputeSha256(zip);
        }

        return result;
    }

    private static IEnumerator DownloadFile(string url, string destPath, string expectedSha256)
    {
        using UnityWebRequest request = UnityWebRequest.Get(url);
        request.downloadHandler = new DownloadHandlerFile(destPath);
        request.timeout = 120;
        yield return request.SendWebRequest();

        if (request.isNetworkError || request.isHttpError)
        {
            DVMPMod.LogError($"Download failed: {url} — {request.error}");
            if (File.Exists(destPath))
                File.Delete(destPath);
            yield break;
        }

        if (!string.IsNullOrEmpty(expectedSha256))
        {
            string actual = FileHashUtil.ComputeSha256(destPath);
            if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                DVMPMod.LogError($"Hash mismatch for {destPath}");
                File.Delete(destPath);
            }
        }
    }

    private static bool InstallModZip(string zipPath, string modId)
    {
        try
        {
            string modsPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Mods"));
            string targetDir = Path.Combine(modsPath, modId);

            if (Directory.Exists(targetDir))
            {
                foreach (string file in Directory.GetFiles(targetDir))
                    File.Delete(file);
                foreach (string dir in Directory.GetDirectories(targetDir))
                    Directory.Delete(dir, true);
            }
            else
            {
                Directory.CreateDirectory(targetDir);
            }

            ZipFile.ExtractToDirectory(zipPath, targetDir);
            File.WriteAllText(Path.Combine(targetDir, ".dvmp.sha256"), FileHashUtil.ComputeSha256(zipPath));
            DVMPMod.Log($"Installed mod {modId} from server");
            return true;
        }
        catch (Exception ex)
        {
            DVMPMod.LogError($"Install failed for {modId}: {ex.Message}");
            return false;
        }
    }

    private static string BuildDownloadUrl(string host, int httpPort, string modId, string manifestUrl)
    {
        if (!string.IsNullOrEmpty(manifestUrl) && manifestUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return manifestUrl;

        if (!host.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return $"http://{host}:{httpPort}/api/mods/{Uri.EscapeDataString(modId)}/download";

        return $"{host.TrimEnd('/')}/api/mods/{Uri.EscapeDataString(modId)}/download";
    }
}
