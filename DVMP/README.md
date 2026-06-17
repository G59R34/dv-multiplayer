# DVMP — Derail Valley Multiplayer (Universal)

BeamMP-style universal multiplayer for Derail Valley: dedicated server application, automatic mod sync, and the existing Multiplayer mod for in-game simulation sync.

## Architecture

```
DVMP/
├── Shared/          Protocol, mod manifest, sync comparison (netstandard2.0)
├── Server/          Dedicated server app (.NET 8) — mod hosting + session broker
├── Client/          In-game UMM mod — universal join UI + mod downloader
└── build/           Output folder
```

| Component | Role |
|-----------|------|
| **DVMP.Server** | HTTP mod repository, web dashboard, LiteNetLib session broker |
| **DVMP.Client** | Universal server browser, auto mod sync, connects via **Multiplayer** mod |
| **Multiplayer** | Existing mod — train/job/world sync (unchanged, required dependency) |

> Derail Valley has no official headless mode. The dedicated server hosts **mods and session metadata**. A player (or `autoLaunchGameHost`) must run the game as simulation host on the game port.

## Quick start — Server

1. Build: `dotnet build DVMP/DVMP.sln -c Release`
2. Run: `DVMP/Server/bin/Release/net8.0/DVMP.Server.exe`
3. Open dashboard: `http://localhost:30800`
4. Drop mod `.zip` files into `Mods/` (each zip must contain `info.json` at root)
5. Edit `server-config.json` for name, ports, password, game version

### Server ports

| Port | Purpose |
|------|---------|
| **30800** (HTTP) | Mod manifest, downloads, status API, web UI |
| **7777** (UDP) | DVMP handshake + Multiplayer game traffic |

### API

- `GET /api/manifest` — full server manifest with mod hashes
- `GET /api/mods/{id}/download` — mod zip download
- `GET /api/status` — online status JSON

## Quick start — Client

1. Install **Multiplayer** mod (this repo) and **DVMP** mod
2. Copy `DVMP/build/Client/*` → `Derail Valley/Mods/DVMP/`
3. Main menu → **Universal** → enter server address → **Join**
4. DVMP downloads missing mods, verifies SHA-256, installs to `Mods/`, then connects

## Mod packaging for servers

Place zips in the server's `Mods/` folder:

```
Mods/
  SomeMod.zip
    info.json      ← required (Id, Version, etc.)
    SomeMod.dll
    ...
```

The server scans zips, computes SHA-256, and publishes the manifest automatically.

## Configuration

See `Server/server-config.json`:

- `autoLaunchGameHost` — optionally launch DV executable as host (set `gameExecutablePath`)
- `allowTestJoins` — passed through to clients joining with synced mods
- `advertiseToLobby` — register with public HTTP lobby (future)

## Building everything

```powershell
cd dv-multiplayer
dotnet build DVMP/DVMP.sln -c Release
dotnet build Multiplayer.sln -c Release   # required dependency
```

## Roadmap

- [ ] Public server list in universal browser
- [ ] Auto-launch game host from dedicated server
- [ ] Delta mod updates (rsync-style)
- [ ] True headless when DV supports it
