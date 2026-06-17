using DVMP.Shared.ModSync;
using DVMP.Shared.Protocol;
using Newtonsoft.Json;
using System;
using System.Collections;
using System.IO;
using System.Net;
using UnityEngine;
using UnityEngine.Networking;

namespace DVMP.ModSync;

internal sealed class ServerStatusResponse
{
    public int players { get; set; }
    public int maxPlayers { get; set; }
}

public static class ModManifestClient
{
    public static IEnumerator FetchManifest(string host, int httpPort, Action<ServerManifest> onSuccess, Action<string> onError)
    {
        string url = BuildUrl(host, httpPort, "/api/manifest");
        using UnityWebRequest request = UnityWebRequest.Get(url);
        request.timeout = 20;
        yield return request.SendWebRequest();

        if (request.isNetworkError || request.isHttpError)
        {
            onError?.Invoke($"{request.responseCode} {request.error}");
            yield break;
        }

        try
        {
            ServerManifest manifest = JsonConvert.DeserializeObject<ServerManifest>(request.downloadHandler.text);
            if (manifest == null)
            {
                onError?.Invoke("Empty manifest");
                yield break;
            }
            onSuccess?.Invoke(manifest);
        }
        catch (Exception ex)
        {
            onError?.Invoke(ex.Message);
        }
    }

    public static IEnumerator FetchStatus(string host, int httpPort, Action<int, int> onPlayers, Action<string> onError)
    {
        string url = BuildUrl(host, httpPort, "/api/status");
        using UnityWebRequest request = UnityWebRequest.Get(url);
        request.timeout = 10;
        yield return request.SendWebRequest();

        if (request.isNetworkError || request.isHttpError)
        {
            onError?.Invoke(request.error);
            yield break;
        }

        try
        {
            ServerStatusResponse status = JsonConvert.DeserializeObject<ServerStatusResponse>(request.downloadHandler.text);
            int players = status?.players ?? 0;
            int max = status?.maxPlayers ?? 8;
            onPlayers?.Invoke(players, max);
        }
        catch (Exception ex)
        {
            onError?.Invoke(ex.Message);
        }
    }

    private static string BuildUrl(string host, int port, string path)
    {
        if (!host.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            host = $"http://{host}:{port}";
        return host.TrimEnd('/') + path;
    }
}
