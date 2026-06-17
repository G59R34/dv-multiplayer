using DVMP.Server.Services;
using DVMP.Shared.Config;
using Spectre.Console;

namespace DVMP.Server;

public static class ServerApp
{
    public static async Task RunAsync(string rootDirectory)
    {
        AnsiConsole.Write(new FigletText("DVMP").Color(Color.Cyan1));
        AnsiConsole.MarkupLine("[grey]Derail Valley Multiplayer — Universal Dedicated Server[/]");
        AnsiConsole.WriteLine();

        ServerConfig config = ConfigLoader.Load(rootDirectory);
        ConfigLoader.Save(rootDirectory, config);

        var mods = new ModRepository(config, rootDirectory);
        using var broker = new SessionBroker(config, mods);

        broker.OnLog += msg => AnsiConsole.MarkupLine($"[grey]{Markup.Escape(msg)}[/]");

        if (!broker.Start())
        {
            AnsiConsole.MarkupLine($"[red]Failed to start session broker on port {config.GamePort}[/]");
            return;
        }

        WebApplication web = WebApiHost.Build(config, mods, broker, rootDirectory);
        _ = web.RunAsync();

        AnsiConsole.MarkupLine($"[green]Server online[/]");
        AnsiConsole.MarkupLine($"  HTTP  [cyan]http://localhost:{config.HttpPort}[/]");
        AnsiConsole.MarkupLine($"  Game  [cyan]UDP {config.GamePort}[/]");
        AnsiConsole.MarkupLine($"  Mods  [cyan]{mods.ModsDirectory}[/]");
        AnsiConsole.WriteLine();

        var table = new Table().Border(TableBorder.Rounded).AddColumn("Setting").AddColumn("Value");
        table.AddRow("Name", config.ServerName);
        table.AddRow("Mods", mods.ScanModsDirectory().Count.ToString());
        table.AddRow("Password", string.IsNullOrEmpty(config.Password) ? "None" : "Set");
        AnsiConsole.Write(table);
        AnsiConsole.WriteLine();

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

        var lastRender = DateTime.UtcNow;
        while (!cts.Token.IsCancellationRequested)
        {
            broker.Poll();

            if ((DateTime.UtcNow - lastRender).TotalSeconds >= 5)
            {
                lastRender = DateTime.UtcNow;
                AnsiConsole.MarkupLine($"[grey]{DateTime.Now:HH:mm:ss}[/] Players: [cyan]{broker.ConnectedCount}[/]/{config.MaxPlayers}");
            }

            await Task.Delay(15, cts.Token).ConfigureAwait(false);
        }

        AnsiConsole.MarkupLine("[yellow]Shutting down...[/]");
        await web.StopAsync();
    }
}
