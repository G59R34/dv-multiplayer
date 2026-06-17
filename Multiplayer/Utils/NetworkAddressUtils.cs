using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Multiplayer.Utils;

public static class NetworkAddressUtils
{
    public static bool IsOnSameLAN(string targetIpv4)
    {
        if (!IPAddress.TryParse(targetIpv4, out IPAddress target))
            return false;

        foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (networkInterface.OperationalStatus != OperationalStatus.Up)
                continue;

            if (networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;

            foreach (UnicastIPAddressInformation address in networkInterface.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily != AddressFamily.InterNetwork)
                    continue;

                if (address.IPv4Mask == null)
                    continue;

                if (IsSameSubnet(address.Address, target, address.IPv4Mask))
                    return true;
            }
        }

        return false;
    }

    private static bool IsSameSubnet(IPAddress local, IPAddress remote, IPAddress mask)
    {
        byte[] localBytes = local.GetAddressBytes();
        byte[] remoteBytes = remote.GetAddressBytes();
        byte[] maskBytes = mask.GetAddressBytes();

        if (localBytes.Length != remoteBytes.Length || localBytes.Length != maskBytes.Length)
            return false;

        for (int i = 0; i < localBytes.Length; i++)
        {
            if ((localBytes[i] & maskBytes[i]) != (remoteBytes[i] & maskBytes[i]))
                return false;
        }

        return true;
    }
}
