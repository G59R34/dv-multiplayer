using DVMP.Server.Services;
using DVMP.Shared.Config;
using DVMP.Shared.ModSync;
using Newtonsoft.Json;

namespace DVMP.Server;

public static class ConfigLoader
{
    public static ServerConfig Load(string rootDirectory)
    {
        string path = Path.Combine(rootDirectory, "server-config.json");
        if (!File.Exists(path))
            return new ServerConfig();

        var config = JsonConvert.DeserializeObject<ServerConfig>(File.ReadAllText(path)) ?? new ServerConfig();
        if (string.IsNullOrWhiteSpace(config.ServerId))
            config.ServerId = Guid.NewGuid().ToString("N");

        return config;
    }

    public static void Save(string rootDirectory, ServerConfig config)
    {
        string path = Path.Combine(rootDirectory, "server-config.json");
        File.WriteAllText(path, JsonConvert.SerializeObject(config, Formatting.Indented));
    }
}

public static class WebApiHost
{
    public static WebApplication Build(ServerConfig config, ModRepository mods, SessionBroker broker, string contentRoot)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = contentRoot,
            Args = Array.Empty<string>()
        });

        builder.WebHost.UseUrls($"http://0.0.0.0:{config.HttpPort}");

        var app = builder.Build();

        app.MapGet("/api/status", () => Results.Json(new
        {
            status = "online",
            config.ServerName,
            config.ServerId,
            players = broker.ConnectedCount,
            config.MaxPlayers,
            config.GameVersion,
            config.MultiplayerVersion,
            dvmpVersion = DVMP.Shared.Protocol.DvmpConstants.ProtocolVersion,
            config.GamePort
        }));

        app.MapGet("/api/manifest", () =>
        {
            ServerManifest manifest = mods.LoadOrBuildManifest(broker.ConnectedCount);
            mods.SaveManifest(manifest);
            return Results.Json(manifest);
        });

        app.MapGet("/api/mods", () => Results.Json(mods.ScanModsDirectory()));

        app.MapGet("/api/mods/{modId}/download", (string modId) =>
        {
            string? file = mods.ResolveModFile(modId);
            if (file == null)
                return Results.NotFound();

            return Results.File(file, "application/zip", Path.GetFileName(file), enableRangeProcessing: true);
        });

        app.MapGet("/", () => Results.Content(BuildDashboardHtml(config, broker), "text/html"));

        return app;
    }

    private static string BuildDashboardHtml(ServerConfig config, SessionBroker broker)
    {
        return $@"<!DOCTYPE html>
<html lang=""en"">
<head>
  <meta charset=""utf-8""/>
  <meta name=""viewport"" content=""width=device-width, initial-scale=1""/>
  <title>{config.ServerName} — DVMP</title>
  <style>
    :root {{ --bg:#0f1419; --card:#1a2332; --accent:#3d9cf5; --text:#e8eef5; --muted:#8ba3bc; }}
    * {{ box-sizing:border-box; margin:0; padding:0; }}
    body {{ font-family:Segoe UI,system-ui,sans-serif; background:linear-gradient(135deg,#0f1419,#162033); color:var(--text); min-height:100vh; }}
    .wrap {{ max-width:960px; margin:0 auto; padding:2rem; }}
    h1 {{ font-size:1.8rem; margin-bottom:.25rem; }}
    .sub {{ color:var(--muted); margin-bottom:2rem; }}
    .grid {{ display:grid; grid-template-columns:repeat(auto-fit,minmax(200px,1fr)); gap:1rem; margin-bottom:2rem; }}
    .card {{ background:var(--card); border-radius:12px; padding:1.25rem; border:1px solid #2a3a50; }}
    .card h3 {{ font-size:.75rem; text-transform:uppercase; letter-spacing:.08em; color:var(--muted); margin-bottom:.5rem; }}
    .card .val {{ font-size:1.5rem; font-weight:600; color:var(--accent); }}
    a {{ color:var(--accent); }}
    .badge {{ display:inline-block; background:#1e3a2f; color:#5dffa8; padding:.2rem .6rem; border-radius:999px; font-size:.8rem; }}
  </style>
</head>
<body>
  <div class=""wrap"">
    <h1>{System.Net.WebUtility.HtmlEncode(config.ServerName)}</h1>
    <p class=""sub"">DVMP Universal Dedicated Server &middot; <span class=""badge"">ONLINE</span></p>
    <div class=""grid"">
      <div class=""card""><h3>Players</h3><div class=""val"">{broker.ConnectedCount} / {config.MaxPlayers}</div></div>
      <div class=""card""><h3>Game Port</h3><div class=""val"">{config.GamePort}</div></div>
      <div class=""card""><h3>Game Version</h3><div class=""val"">{config.GameVersion}</div></div>
      <div class=""card""><h3>MP Version</h3><div class=""val"">{config.MultiplayerVersion}</div></div>
    </div>
    <p><a href=""/api/manifest"">Mod manifest (JSON)</a> &middot; <a href=""/api/status"">Status API</a></p>
    <p class=""sub"" style=""margin-top:2rem"">{System.Net.WebUtility.HtmlEncode(config.ServerDetails)}</p>
  </div>
</body>
</html>";
    }
}
