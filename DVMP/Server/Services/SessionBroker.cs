using DVMP.Shared.Config;
using DVMP.Shared.ModSync;
using DVMP.Shared.Protocol;
using LiteNetLib;
using LiteNetLib.Utils;
using System.Net;
using System.Text;

namespace DVMP.Server.Services;

/// <summary>
/// Lightweight LiteNetLib service for DVMP status pings and mod-sync verification.
/// Full game simulation uses the same port via the in-game Multiplayer host process.
/// </summary>
public sealed class SessionBroker : IDisposable
{
    private readonly ServerConfig _config;
    private readonly ModRepository _mods;
    private readonly NetManager _net;
    private readonly EventBasedNetListener _listener;
    private readonly Dictionary<int, ConnectedClient> _clients = new();
    private readonly object _lock = new();

    public event Action<string>? OnLog;

    public SessionBroker(ServerConfig config, ModRepository mods)
    {
        _config = config;
        _mods = mods;
        _listener = new EventBasedNetListener();
        _net = new NetManager(_listener)
        {
            UnconnectedMessagesEnabled = true,
            BroadcastReceiveEnabled = true,
            DisconnectTimeout = 15000
        };

        _listener.ConnectionRequestEvent += OnConnectionRequest;
        _listener.PeerConnectedEvent += peer => Log($"Peer connected: {peer.Id}");
        _listener.PeerDisconnectedEvent += (peer, info) =>
        {
            lock (_lock) _clients.Remove(peer.Id);
            Log($"Peer disconnected: {peer.Id} ({info.Reason})");
        };
        _listener.NetworkReceiveEvent += OnNetworkReceive;
        _listener.NetworkReceiveUnconnectedEvent += OnUnconnectedReceive;
    }

    public int ConnectedCount
    {
        get { lock (_lock) return _clients.Count; }
    }

    public bool Start()
    {
        return _net.Start(_config.GamePort);
    }

    public void Poll() => _net.PollEvents();

    private void OnConnectionRequest(ConnectionRequest request)
    {
        if (_clients.Count >= _config.MaxPlayers)
        {
            request.Reject(Encoding.UTF8.GetBytes("Server full"));
            return;
        }

        request.Accept();
    }

    private void OnNetworkReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod method)
    {
        try
        {
            if (reader.GetString() != DvmpConstants.ModSyncMagic)
                return;

            byte version = reader.GetByte();
            if (version != DvmpConstants.ModSyncProtocolVersion)
            {
                SendError(peer, "Unsupported DVMP protocol version");
                return;
            }

            byte messageType = reader.GetByte();
            switch (messageType)
            {
                case 1: // Hello
                    HandleHello(peer, reader);
                    break;
                case 3: // ModVerify
                    HandleModVerify(peer, reader);
                    break;
            }
        }
        catch (Exception ex)
        {
            Log($"Packet error from {peer.Id}: {ex.Message}");
        }
        finally
        {
            reader.Recycle();
        }
    }

    private void HandleHello(NetPeer peer, NetPacketReader reader)
    {
        string username = reader.GetString();
        lock (_lock)
        {
            _clients[peer.Id] = new ConnectedClient(peer, username, DateTime.UtcNow);
        }

        var writer = new NetDataWriter();
        writer.Put(DvmpConstants.ModSyncMagic);
        writer.Put(DvmpConstants.ModSyncProtocolVersion);
        writer.Put((byte)2); // Welcome
        writer.Put(_config.ServerName);
        writer.Put(_config.HttpPort);
        writer.Put(_mods.LoadOrBuildManifest(ConnectedCount).Mods.Count);
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private void HandleModVerify(NetPeer peer, NetPacketReader reader)
    {
        int count = reader.GetInt();
        var clientHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < count; i++)
        {
            clientHashes[reader.GetString()] = reader.GetString();
        }

        ServerManifest manifest = _mods.LoadOrBuildManifest(ConnectedCount);
        var plan = ModSyncComparer.BuildPlan(manifest, clientHashes);
        bool ok = !ModSyncComparer.RequiresDownload(plan);

        var writer = new NetDataWriter();
        writer.Put(DvmpConstants.ModSyncMagic);
        writer.Put(DvmpConstants.ModSyncProtocolVersion);
        writer.Put((byte)4); // ModVerifyResult
        writer.Put(ok);
        writer.Put(plan.Count(p => p.Action != ModSyncAction.UpToDate));
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private void SendError(NetPeer peer, string message)
    {
        var writer = new NetDataWriter();
        writer.Put(DvmpConstants.ModSyncMagic);
        writer.Put(DvmpConstants.ModSyncProtocolVersion);
        writer.Put((byte)255);
        writer.Put(message);
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private void OnUnconnectedReceive(IPEndPoint remote, NetPacketReader reader, UnconnectedMessageType type)
    {
        try
        {
            if (reader.GetString() != "DVMP_PING")
                return;

            var writer = new NetDataWriter();
            writer.Put("DVMP_PONG");
            writer.Put(_config.ServerName);
            writer.Put(ConnectedCount);
            writer.Put(_config.MaxPlayers);
            _net.SendUnconnectedMessage(writer, remote);
        }
        catch { }
        finally
        {
            reader.Recycle();
        }
    }

    private void Log(string message) => OnLog?.Invoke(message);

    public void Dispose()
    {
        _net.Stop();
    }

    private sealed record ConnectedClient(NetPeer Peer, string Username, DateTime ConnectedAt);
}
