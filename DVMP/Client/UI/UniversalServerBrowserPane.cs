using DV.Localization;
using DV.UI;
using DV.UIFramework;
using DV.Utils;
using DVMP.ModSync;
using DVMP.Networking;
using DVMP.Patches;
using DVMP.Shared.ModSync;
using LiteNetLib;
using Multiplayer.Components.MainMenu;
using Multiplayer.Components.Networking;
using Multiplayer.Utils;
using Multiplayer.Patches.MainMenu;
using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using LocaleKeys = DVMP.Locale;

namespace DVMP.UI;

public class UniversalServerBrowserPane : MonoBehaviour
{
    private TMP_InputField addressField;
    private TMP_InputField httpPortField;
    private TMP_InputField gamePortField;
    private TMP_InputField passwordField;
    private TextMeshProUGUI statusText;
    private TextMeshProUGUI detailsText;
    private ButtonDV joinButton;
    private ButtonDV refreshButton;
    private bool busy;

    public void Awake()
    {
        BuildUI();
    }

    private void BuildUI()
    {
        GameObject.Destroy(this.gameObject.FindChildByName("Text Content")?.gameObject);
        GameObject.Destroy(this.gameObject.FindChildByName("GRID VIEW")?.gameObject);
        GameObject.Destroy(this.gameObject.FindChildByName("Thumbnail")?.gameObject);
        GameObject.Destroy(this.gameObject.FindChildByName("ButtonTextIcon Load")?.gameObject);

        GameObject titleObj = this.gameObject.FindChildByName("Title");
        if (titleObj != null)
        {
            GameObject.Destroy(titleObj.GetComponentInChildren<I2.Loc.Localize>());
            var loc = titleObj.GetComponentInChildren<Localize>();
            if (loc != null)
            {
                loc.key = LocaleKeys.BROWSER_TITLE_KEY;
                loc.UpdateLocalization();
            }
        }

        GameObject desc = this.gameObject.FindChildByName("Save Description");
        if (desc != null)
        {
            var nameText = desc.FindChildByName("text list [noloc]")?.GetComponentInChildren<TextMeshProUGUI>();
            if (nameText != null)
                nameText.text = DvmpLocale.Get(LocaleKeys.MENU_UNIVERSAL_JOIN_KEY);

            detailsText = desc.GetComponentInChildren<TextMeshProUGUI>();
            if (detailsText != null)
            {
                detailsText.text = DvmpLocale.Get(LocaleKeys.MENU_UNIVERSAL_JOIN_KEY);
                detailsText.fontSize = 16;
            }
        }

        GameObject goMMC = GameObject.FindObjectOfType<MainMenuController>().gameObject;
        GameObject inputPrefab = MainMenuThingsAndStuff.Instance?.references?.popupTextInput?.gameObject
            ?.FindChildByName("TextFieldTextIcon");

        if (inputPrefab != null && desc != null)
        {
            addressField = CreateField(inputPrefab, desc.transform, "Address", DVMPMod.Settings.LastServerAddress, 0);
            httpPortField = CreateField(inputPrefab, desc.transform, "HTTP", DVMPMod.Settings.LastHttpPort.ToString(), -50);
            gamePortField = CreateField(inputPrefab, desc.transform, "Game", DVMPMod.Settings.LastGamePort.ToString(), -100);
            passwordField = CreateField(inputPrefab, desc.transform, "Password", string.Empty, -150);
        }

        GameObject goJoin = gameObject.UpdateButton("ButtonTextIcon Save", "ButtonTextIcon Join", LocaleKeys.BROWSER_JOIN_KEY, null, Multiplayer.Multiplayer.AssetIndex.connectIcon);
        GameObject goRefresh = gameObject.UpdateButton("ButtonIcon Delete", "ButtonIcon Refresh", LocaleKeys.BROWSER_REFRESH_KEY, null, Multiplayer.Multiplayer.AssetIndex.refreshIcon);

        if (goJoin != null)
        {
            joinButton = goJoin.GetComponent<ButtonDV>();
            joinButton.onClick.AddListener(JoinAction);
        }

        if (goRefresh != null)
        {
            refreshButton = goRefresh.GetComponent<ButtonDV>();
            refreshButton.onClick.AddListener(RefreshStatus);
        }

        statusText = new GameObject("DVMP Status", typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        statusText.transform.SetParent(desc != null ? desc.transform : transform, false);
        statusText.fontSize = 14;
        statusText.color = new Color(0.7f, 0.85f, 1f);
        var rt = statusText.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0, 0);
        rt.anchorMax = new Vector2(1, 0);
        rt.pivot = new Vector2(0.5f, 0);
        rt.sizeDelta = new Vector2(0, 40);
        rt.anchoredPosition = new Vector2(0, 20);

        RefreshStatus();
    }

    private static TMP_InputField CreateField(GameObject prefab, Transform parent, string label, string value, float yOffset)
    {
        GameObject row = Instantiate(prefab, parent);
        row.name = $"Field {label}";
        var rt = row.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0, 1);
        rt.anchorMax = new Vector2(1, 1);
        rt.pivot = new Vector2(0.5f, 1);
        rt.anchoredPosition = new Vector2(0, yOffset);
        rt.sizeDelta = new Vector2(-40, 40);

        var field = row.GetComponentInChildren<TMP_InputField>();
        if (field != null)
            field.text = value;

        var labelText = row.GetComponentInChildren<TextMeshProUGUI>();
        if (labelText != null && labelText != field?.textComponent)
            labelText.text = label;

        return field;
    }

    private void RefreshStatus()
    {
        if (busy || addressField == null)
            return;

        string host = addressField.text.Trim();
        if (string.IsNullOrEmpty(host))
        {
            SetStatus(DvmpLocale.Get(LocaleKeys.BROWSER_ADDRESS_KEY));
            return;
        }

        int httpPort = ParsePort(httpPortField?.text, DVMPMod.Settings.LastHttpPort);
        StartCoroutine(ModManifestClient.FetchStatus(host, httpPort,
            (players, max) => SetStatus($"[DVMP] {players}/{max} players online"),
            err => SetStatus($"Status: {err}")));
    }

    private void JoinAction()
    {
        if (busy)
            return;

        string host = addressField.text.Trim();
        if (string.IsNullOrEmpty(host))
            return;

        int httpPort = ParsePort(httpPortField?.text, 30800);
        int gamePort = ParsePort(gamePortField?.text, 7777);
        string password = passwordField?.text ?? string.Empty;

        DVMPMod.Settings.LastServerAddress = host;
        DVMPMod.Settings.LastHttpPort = httpPort;
        DVMPMod.Settings.LastGamePort = gamePort;
        DVMPMod.Settings.Save(DVMPMod.ModEntry);

        StartCoroutine(JoinFlow(host, httpPort, gamePort, password));
    }

    private IEnumerator JoinFlow(string host, int httpPort, int gamePort, string password)
    {
        busy = true;
        SetButtons(false);
        SetStatus(DvmpLocale.Get(LocaleKeys.BROWSER_SYNCING_KEY));

        ServerManifest manifest = null;
        string manifestError = null;
        yield return ModManifestClient.FetchManifest(host, httpPort,
            m => manifest = m,
            e => manifestError = e);

        if (manifest == null)
        {
            SetStatus(DvmpLocale.Get(LocaleKeys.SYNC_FAILED_KEY, manifestError));
            busy = false;
            SetButtons(true);
            yield break;
        }

        if (detailsText != null)
        {
            detailsText.text = $"<b>{manifest.ServerName}</b>\n{manifest.ServerDetails}\n\n" +
                               $"Game {manifest.GameVersion} · MP {manifest.MultiplayerVersion}\n" +
                               DvmpLocale.Get("dvmp/browser/mods", manifest.Mods.Count.ToString());
        }

        bool restartRequired = false;
        string syncMessage = null;
        var sync = new ModSyncManager();
        sync.OnProgress += p => SetStatus($"{p.Phase}: {p.ModId}");
        sync.OnComplete += (restart, msg) => { restartRequired = restart; syncMessage = msg; };

        if (DVMPMod.Settings.AutoSyncMods)
            yield return sync.SyncFromServer(host, httpPort, manifest);

        if (restartRequired)
        {
            MainMenuThingsAndStuff.Instance?.ShowOkPopup(DvmpLocale.Get(syncMessage ?? LocaleKeys.SYNC_RESTART_KEY), () => { });
            busy = false;
            SetButtons(true);
            yield break;
        }

        SetStatus(DvmpLocale.Get(LocaleKeys.BROWSER_CONNECTING_KEY));

        DvmpJoinContext.PendingManifest = manifest;
        Multiplayer.Multiplayer.Settings.TestJoinMode = true;

        using var session = new DvmpSessionClient();
        yield return session.ConnectAndVerify(host, gamePort, DVMPMod.Settings.LastServerAddress,
            ModSyncManager.ScanLocalModHashes());

        if (!session.IsVerified && !string.IsNullOrEmpty(session.Error))
            DVMPMod.LogWarning($"DVMP verify: {session.Error}");

        NetworkLifecycle.Instance.IsSinglePlayer = false;
        NetworkLifecycle.Instance.StartClient(host, gamePort, password, false, OnDisconnect);

        busy = false;
        SetButtons(true);
        SetStatus("Connected — loading world...");
    }

    private void OnDisconnect(LiteNetLib.DisconnectReason reason, string message)
    {
        DVMPMod.LogWarning($"Disconnected: {reason} {message}");
    }

    private void SetStatus(string text)
    {
        if (statusText != null)
            statusText.text = text;
        DVMPMod.Log(text);
    }

    private void SetButtons(bool enabled)
    {
        joinButton?.ToggleInteractable(enabled);
        refreshButton?.ToggleInteractable(enabled);
    }

    private static int ParsePort(string text, int fallback) =>
        int.TryParse(text, out int port) ? port : fallback;
}
