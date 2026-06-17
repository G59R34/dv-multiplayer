using DVMP.Shared.ModSync;
using DVMP.Shared.Protocol;
using LiteNetLib;
using LiteNetLib.Utils;
using System;
using System.Collections;
using System.Collections.Generic;

namespace DVMP.Networking;

public sealed class DvmpSessionClient : IDisposable
{
    private readonly EventBasedNetListener _listener = new();
    private readonly NetManager _client;
    private NetPeer _peer;
    private bool _welcomeReceived;
    private bool _verifyResult;
    private string _error;

    public DvmpSessionClient()
    {
        _client = new NetManager(_listener) { UnconnectedMessagesEnabled = true };
        _listener.PeerConnectedEvent += peer => SendHello(peer);
        _listener.NetworkReceiveEvent += OnReceive;
    }

    public IEnumerator ConnectAndVerify(string host, int gamePort, string username, IReadOnlyDictionary<string, string> localHashes, float timeoutSeconds = 8f)
    {
        if (!_client.Start())
        {
            _error = "Failed to start DVMP client";
            yield break;
        }

        _client.Connect(host, gamePort, string.Empty);
        float start = UnityEngine.Time.realtimeSinceStartup;

        while (!_welcomeReceived && string.IsNullOrEmpty(_error) && UnityEngine.Time.realtimeSinceStartup - start < timeoutSeconds)
        {
            _client.PollEvents();
            yield return null;
        }

        if (!_welcomeReceived)
        {
            _error ??= "DVMP handshake timed out";
            yield break;
        }

        SendModVerify(_peer, localHashes);
        start = UnityEngine.Time.realtimeSinceStartup;
        while (!_verifyResult && string.IsNullOrEmpty(_error) && UnityEngine.Time.realtimeSinceStartup - start < timeoutSeconds)
        {
            _client.PollEvents();
            yield return null;
        }
    }

    public bool IsVerified => _verifyResult;
    public string Error => _error;

    private void SendHello(NetPeer peer)
    {
        _peer = peer;
        var writer = new NetDataWriter();
        writer.Put(DvmpConstants.ModSyncMagic);
        writer.Put(DvmpConstants.ModSyncProtocolVersion);
        writer.Put((byte)1);
        writer.Put(UnityEngine.PlayerPrefs.GetString("DVMP_Username", Environment.UserName));
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private static void SendModVerify(NetPeer peer, IReadOnlyDictionary<string, string> hashes)
    {
        var writer = new NetDataWriter();
        writer.Put(DvmpConstants.ModSyncMagic);
        writer.Put(DvmpConstants.ModSyncProtocolVersion);
        writer.Put((byte)3);
        writer.Put(hashes.Count);
        foreach (var kv in hashes)
        {
            writer.Put(kv.Key);
            writer.Put(kv.Value);
        }
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private void OnReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod method)
    {
        try
        {
            if (reader.GetString() != DvmpConstants.ModSyncMagic)
                return;

            reader.GetByte(); // version
            byte type = reader.GetByte();
            switch (type)
            {
                case 2:
                    reader.GetString(); // server name
                    reader.GetInt(); // http port
                    reader.GetInt(); // mod count
                    _welcomeReceived = true;
                    break;
                case 4:
                    _verifyResult = reader.GetBool();
                    reader.GetInt(); // outdated count
                    break;
                case 255:
                    _error = reader.GetString();
                    break;
            }
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
        finally
        {
            reader.Recycle();
        }
    }

    public void Dispose()
    {
        _client?.Stop();
    }
}
