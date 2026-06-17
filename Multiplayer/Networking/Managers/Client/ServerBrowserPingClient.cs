using LiteNetLib;
using LiteNetLib.Utils;
using Multiplayer.Networking.Packets.Unconnected;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using UnityEngine;

namespace Multiplayer.Networking.Managers.Client;

public class ServerBrowserPingClient : IDisposable
{
    private const int PingTimeoutMs = 5000;

    private readonly EventBasedNetListener listener = new();
    private readonly NetManager netManager;
    private readonly NetPacketProcessor processor = new();
    private readonly NetDataWriter writer = new();
    private readonly Dictionary<string, PingRequest> activePingsByServerId = [];
    private readonly Dictionary<string, string> endpointToServerId = [];

    public event Action<string, int> OnPingResult;

    private sealed class PingRequest
    {
        public float StartTime;
        public bool ResponseReceived;
    }

    public ServerBrowserPingClient()
    {
        netManager = new NetManager(listener)
        {
            UnconnectedMessagesEnabled = true,
            IPv6Enabled = true,
            AutoRecycle = true,
        };

        listener.NetworkReceiveUnconnectedEvent += OnNetworkReceiveUnconnected;
        processor.SubscribeReusable<UnconnectedPingPacket, IPEndPoint>(OnUnconnectedPingPacket);

        if (!netManager.Start())
            Multiplayer.LogError("ServerBrowserPingClient failed to start");
    }

    public void PollEvents() => netManager?.PollEvents();

    public void CheckTimeouts()
    {
        float now = Time.realtimeSinceStartup;

        foreach (KeyValuePair<string, PingRequest> entry in new List<KeyValuePair<string, PingRequest>>(activePingsByServerId))
        {
            PingRequest request = entry.Value;
            if (request.ResponseReceived)
                continue;

            if ((now - request.StartTime) * 1000f < PingTimeoutMs)
                continue;

            RemovePing(entry.Key);
            OnPingResult?.Invoke(entry.Key, -1);
        }
    }

    public void SendPing(string serverId, string ipv4, string ipv6, int port)
    {
        if (string.IsNullOrEmpty(serverId) || port < 1024)
            return;

        if (string.IsNullOrEmpty(ipv4) && string.IsNullOrEmpty(ipv6))
            return;

        RemovePing(serverId);
        activePingsByServerId[serverId] = new PingRequest { StartTime = Time.realtimeSinceStartup };

        UnconnectedPingPacket packet = new()
        {
            ServerID = Encoding.UTF8.GetBytes(serverId)
        };

        writer.Reset();
        processor.Write(writer, packet);

        if (!string.IsNullOrEmpty(ipv4))
        {
            endpointToServerId[EndpointKey(ipv4, port)] = serverId;
            netManager.SendUnconnectedMessage(writer, ipv4, port);
        }

        if (!string.IsNullOrEmpty(ipv6))
        {
            endpointToServerId[EndpointKey(ipv6, port)] = serverId;
            netManager.SendUnconnectedMessage(writer, ipv6, port);
        }
    }

    private void OnNetworkReceiveUnconnected(IPEndPoint remoteEndPoint, NetPacketReader reader, UnconnectedMessageType messageType)
    {
        try
        {
            processor.ReadAllPackets(reader, remoteEndPoint);
        }
        catch (ParseException ex)
        {
            Multiplayer.LogDebug(() => $"ServerBrowserPingClient failed to parse unconnected packet: {ex.Message}");
        }
    }

    private void OnUnconnectedPingPacket(UnconnectedPingPacket packet, IPEndPoint endPoint)
    {
        string endpointKey = EndpointKey(endPoint.Address.ToString(), endPoint.Port);
        if (!endpointToServerId.TryGetValue(endpointKey, out string serverId))
            return;

        if (!activePingsByServerId.TryGetValue(serverId, out PingRequest request) || request.ResponseReceived)
            return;

        request.ResponseReceived = true;
        int pingMs = Mathf.Max(1, (int)((Time.realtimeSinceStartup - request.StartTime) * 1000f / 2f));
        RemovePing(serverId);
        OnPingResult?.Invoke(serverId, pingMs);
    }

    private void RemovePing(string serverId)
    {
        activePingsByServerId.Remove(serverId);

        List<string> staleEndpoints = [];
        foreach (KeyValuePair<string, string> entry in endpointToServerId)
        {
            if (entry.Value == serverId)
                staleEndpoints.Add(entry.Key);
        }

        foreach (string endpoint in staleEndpoints)
            endpointToServerId.Remove(endpoint);
    }

    private static string EndpointKey(string address, int port) => $"{address}:{port}";

    public void Dispose()
    {
        listener.NetworkReceiveUnconnectedEvent -= OnNetworkReceiveUnconnected;
        activePingsByServerId.Clear();
        endpointToServerId.Clear();
        netManager?.Stop();
    }
}
