using DV.Player;
using Multiplayer.Components.Networking;
using Multiplayer.Networking.Managers.Client;
using Multiplayer.Utils;
using UnityEngine;

namespace Multiplayer.Components.Networking.Player;

public static class PlayerTeleportHelper
{
    private const float BesideTargetDistance = 1.5f;

    public static bool TeleportLocalPlayerTo(NetworkedPlayer target)
    {
        if (target == null)
            return false;

        if (!NetworkLifecycle.Instance.IsClientRunning)
            return false;

        Vector3 destination = target.transform.position + target.transform.right * BesideTargetDistance;
        destination.y = target.transform.position.y + 0.05f;

        if (target.IsOnCar && target.OccupiedCar != null)
        {
            PlayerManager.SetCar(target.OccupiedCar);
            PlayerManager.PlayerTransform.localPosition = target.OccupiedCar.transform.InverseTransformPoint(destination);
        }
        else
        {
            PlayerManager.SetCar(null);
            Vector3 absolute = destination - WorldMover.currentMove;
            if (!PlayerManager.IsPlayerPositionValid(absolute))
                absolute = target.transform.position - WorldMover.currentMove;

            PlayerManager.PlayerTransform.position = absolute + WorldMover.currentMove;
        }

        ApplyFacing(target.transform.eulerAngles.y);
        SyncLocalPositionToServer();
        Multiplayer.Log($"Teleported to {target.DisplayName}");
        return true;
    }

    private static void ApplyFacing(float yaw)
    {
        Transform camera = PlayerManager.PlayerCamera.transform;
        Vector3 euler = camera.eulerAngles;
        camera.eulerAngles = new Vector3(euler.x, yaw, euler.z);
    }

    private static void SyncLocalPositionToServer()
    {
        NetworkClient client = NetworkLifecycle.Instance.Client;
        if (client == null)
            return;

        bool onCar = PlayerManager.Car != null;
        Vector3 position = onCar
            ? PlayerManager.PlayerTransform.localPosition
            : PlayerManager.PlayerTransform.GetWorldAbsolutePosition();
        float rotationY = PlayerManager.PlayerCamera.transform.eulerAngles.y;
        ushort carId = onCar ? PlayerManager.Car.GetNetId() : (ushort)0;

        client.SendPlayerPosition(position, Vector3.zero, rotationY, carId, false, onCar, true);
    }
}
