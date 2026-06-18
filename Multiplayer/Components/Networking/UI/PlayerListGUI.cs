using Multiplayer.Components.Networking.Player;
using Multiplayer.Networking.Managers.Client;
using UnityEngine;

namespace Multiplayer.Components.Networking.UI;

public class PlayerListGUI : MonoBehaviour
{
    private const float WINDOW_WIDTH = 340;
    private const float WINDOW_HEIGHT = 0; // Height will be determined by the content
    private const float WINDOW_PADDING = 25;
    private const float TELEPORT_BUTTON_WIDTH = 72;

    public enum PlayerListPosition
    {
        TopLeft,
        TopRight,
        TopCenter
    }

    private bool showPlayerList;
    private string LocalPlayerUsername => NetworkLifecycle.Instance?.Client?.DisplayName ?? Multiplayer.Settings.GetUserName();

    public void RegisterListeners()
    {
        ScreenspaceMouse.Instance.ValueChanged += OnToggle;
    }

    public void UnRegisterListeners()
    {
        ScreenspaceMouse.Instance.ValueChanged -= OnToggle;
        OnToggle(false);
    }

    private void OnToggle(bool status)
    {
        showPlayerList = status && Multiplayer.Settings.ShowPlayerListInAltMouseMode;
    }

    protected void OnGUI()
    {
        if (!showPlayerList)
            return;

        var position = Multiplayer.Settings.PlayerListPosition;
        Rect windowPos;

        if (position == PlayerListPosition.TopCenter || (position == PlayerListPosition.TopLeft && Multiplayer.Settings.ShowStats))
        {
            windowPos = new Rect((Screen.width - WINDOW_WIDTH) / 2f, WINDOW_PADDING, WINDOW_WIDTH, WINDOW_HEIGHT);
        }
        else if (position == PlayerListPosition.TopRight)
        {
            windowPos = new Rect(Screen.width - WINDOW_WIDTH - WINDOW_PADDING, WINDOW_PADDING, WINDOW_WIDTH, WINDOW_HEIGHT);
        }
        else
        {
            windowPos = new Rect(WINDOW_PADDING, WINDOW_PADDING, WINDOW_WIDTH, WINDOW_HEIGHT);
        }

        GUILayout.Window(157031520, windowPos, DrawPlayerList, Locale.PLAYER_LIST__TITLE);
    }

    private static string TeleportLabel =>
        Locale.PLAYER_LIST__TELEPORT == Locale.MISSING_TRANSLATION ? "Teleport" : Locale.PLAYER_LIST__TELEPORT;

    private static string YouLabel =>
        Locale.PLAYER_LIST__YOU == Locale.MISSING_TRANSLATION ? "(you)" : Locale.PLAYER_LIST__YOU;

    private void DrawPlayerList(int windowId)
    {
        if (!NetworkLifecycle.Instance.IsClientRunning)
        {
            GUILayout.Label("Not in game");
            return;
        }

        ClientPlayerManager playerManager = NetworkLifecycle.Instance.Client.ClientPlayerManager;

        foreach (NetworkedPlayer player in playerManager.Players)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{player.DisplayName} ({player.GetPing()}ms)", GUILayout.ExpandWidth(true));
            if (GUILayout.Button(TeleportLabel, GUILayout.Width(TELEPORT_BUTTON_WIDTH)))
                PlayerTeleportHelper.TeleportLocalPlayerTo(player);
            GUILayout.EndHorizontal();
        }

        GUILayout.Label($"{LocalPlayerUsername} ({NetworkLifecycle.Instance.Client.Ping}ms) {YouLabel}");
    }
}
