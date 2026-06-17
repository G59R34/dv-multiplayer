using DV.Localization;
using DV.Platform.Steam;
using DV.UI;
using DV.UI.Manual;
using DV.UIFramework;
using DV.Utils;
using LiteNetLib;
using MPAPI.Types;
using Multiplayer.API;
using Multiplayer.Components.MainMenu.ServerBrowser;
using Multiplayer.Components.Networking;
using Multiplayer.Components.UI.Controls;
using Multiplayer.Components.Util;
using Multiplayer.Networking.Data;
using Multiplayer.Networking.Managers.Client;
using Multiplayer.Patches.MainMenu;
using Multiplayer.Utils;
using Newtonsoft.Json.Linq;
using Steamworks;
using Steamworks.Data;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using Color = UnityEngine.Color;

namespace Multiplayer.Components.MainMenu;

public class ServerBrowserPane : MonoBehaviour
{
    private const string FORMAT_ALPHA = "<alpha=#50>";

    private enum ConnectionState
    {
        NotConnected,
        JoiningLobby,
        AwaitingPassword,
        AttemptingSteamRelay,
        AttemptingIPv6,
        AttemptingIPv6Punch,
        AttemptingIPv4,
        AttemptingIPv4Punch,
        Connected,
        Failed,
        Aborted
    }

    private const int MAX_PORT_LEN = 5;
    private const int MIN_PORT = 1024;
    private const int MAX_PORT = 49151;
    private const int DEFAULT_PORT = 7777;

    // Gridview variables
    private ServerBrowserGridView serverGridView;
    private IServerBrowserGameDetails selectedServer;

    // Ping tracking
    private float pingTimer = 0f;
    private const float PING_INTERVAL = 2f; // base interval to refresh all pings

    // Button variables
    private ButtonDV buttonJoin;
    private ButtonDV buttonTestJoin;
    private ButtonDV buttonRefresh;
    private ButtonDV buttonDirectIP;

    // Misc GUI Elements
    private TextMeshProUGUI serverName;
    private TextMeshProUGUI detailsPane;
    private GameObject navigationButtonPrefab;
    private Transform detailsContent;
    private CollapsibleElement elementRequiredMods;
    private CollapsibleElement elementExtraMods;

    // Remote server tracking
    private readonly List<IServerBrowserGameDetails> remoteServers = [];
    private bool serverRefreshing = false;
    private float timePassed = 0f; //time since last refresh
    private const int AUTO_REFRESH_TIME = 30; //how often to refresh in auto
    private const int REFRESH_MIN_TIME = 10; //Stop refresh spam
    private const float HTTP_LOBBY_TIMEOUT_SECONDS = 20f;
    private const float STEAM_LOBBY_TIMEOUT_SECONDS = 10f;
    private bool remoteRefreshComplete;
    private int pendingRefreshOperations;

    // Connection parameters
    private string address;
    private int portNumber;
    private Lobby? selectedLobby;
    private static Lobby? joinedLobby;
    public static Lobby? lobbyToJoin;
    string password = null;
    bool direct = false;

    private ConnectionState connectionState = ConnectionState.NotConnected;
    private Popup connectingPopup;
    private int attempt;

    private Lobby[] lobbies;

    private bool incompatibleMods = true;
    private bool selectedServerModsOk = true;
    private bool testJoinAttempt;
    private ServerBrowserPingClient pingClient;
    private bool triedLocalIpv4Fallback;
    private bool triedIpv6Fallback;

    #region setup

    public void Awake()
    {
        Multiplayer.Log("MultiplayerPane Awake()");
        joinedLobby?.Leave();
        joinedLobby = null;

        CleanUI();
        BuildUI();

        SetupServerBrowser();
    }

    public void OnEnable()
    {
        //ensure no incompatible mods are loaded
        incompatibleMods = ModCompatibilityManager.Instance.CheckModCompatibility();

        if (pingClient == null)
        {
            pingClient = new ServerBrowserPingClient();
            pingClient.OnPingResult += OnDirectPingResult;
        }

        this.SetupListeners(true);

        ApplyLimitedModeRestrictions();
        RefreshAction();
    }

    private void ApplyLimitedModeRestrictions()
    {
        buttonDirectIP.ToggleInteractable(true);
        buttonRefresh.ToggleInteractable(true);
    }

    public void OnDisable()
    {
        this.SetupListeners(false);

        if (pingClient != null)
        {
            pingClient.OnPingResult -= OnDirectPingResult;
            pingClient.Dispose();
            pingClient = null;
        }
    }

    public void Update()
    {
        if (SteamworksUtils.HasFullMultiplayerAccess())
            SteamClient.RunCallbacks();

        //Handle server refresh interval
        timePassed += Time.deltaTime;

        if (!serverRefreshing)
        {
            if (timePassed >= AUTO_REFRESH_TIME)
            {
                RefreshAction();
            }
            else if (timePassed >= REFRESH_MIN_TIME)
            {
                buttonRefresh.ToggleInteractable(true);
            }
        }
        else if (remoteRefreshComplete)
        {
            RefreshGridView();
            OnSelectedIndexChanged(serverGridView); //Revalidate any selected servers
            Multiplayer.Log($"Server browser refresh complete — {serverGridView.Items.Count} servers shown ({remoteServers.Count} fetched).");
            remoteRefreshComplete = false;
            serverRefreshing = false;
            timePassed = 0;
            ApplyLimitedModeRestrictions();
        }

        //Handle pinging servers
        pingTimer += Time.deltaTime;

        if (pingTimer >= PING_INTERVAL)
        {
            UpdatePings();
            pingTimer = 0f;
        }

        pingClient?.PollEvents();
        pingClient?.CheckTimeouts();

        if (lobbyToJoin != null && connectionState == ConnectionState.NotConnected)
        {
            //For invites/requests
            Multiplayer.Log($"Player invite initiated/request");

            if (lobbyToJoin.Value.Id.IsValid)
            {
                direct = false;
                var _ = JoinLobby((Lobby)lobbyToJoin);
            }
            else
            {
                Multiplayer.LogWarning("Received invalid lobby invite");
                lobbyToJoin = null;
            }
        }
    }

    public void Start()
    {
        if (!SteamworksUtils.IsLimitedMode)
            return;

        Multiplayer.Log("Limited multiplayer mode — direct IP connect only.");
        MainMenuThingsAndStuff.Instance.ShowOkPopup(Locale.MAIN_MENU__LIMITED_MODE_NOTICE, () => { });
    }

    private void CleanUI()
    {
        GameObject.Destroy(this.FindChildByName("Text Content"));

        GameObject.Destroy(this.FindChildByName("HardcoreSavingBanner"));
        GameObject.Destroy(this.FindChildByName("TutorialSavingBanner"));

        GameObject.Destroy(this.FindChildByName("Thumbnail"));

        GameObject.Destroy(this.FindChildByName("ButtonIcon OpenFolder"));
        GameObject.Destroy(this.FindChildByName("ButtonIcon Rename"));
        GameObject.Destroy(this.FindChildByName("ButtonTextIcon Load"));

    }
    private void BuildUI()
    {

        // Update title
        GameObject titleObj = this.FindChildByName("Title");
        GameObject.Destroy(titleObj.GetComponentInChildren<I2.Loc.Localize>());
        titleObj.GetComponentInChildren<Localize>().key = Locale.SERVER_BROWSER__TITLE_KEY;
        titleObj.GetComponentInChildren<Localize>().UpdateLocalization();

        //Rebuild the save description pane
        GameObject serverWindowGO = this.FindChildByName("Save Description");
        GameObject serverNameGO = serverWindowGO.FindChildByName("text list [noloc]");
        GameObject scrollViewGO = this.FindChildByName("Scroll View");

        //Create new objects
        GameObject serverScroll = Instantiate(scrollViewGO, serverNameGO.transform.position, Quaternion.identity, serverWindowGO.transform);


        /* 
         * Setup server name 
         */
        serverNameGO.name = "Server Title";

        //Positioning
        RectTransform serverNameRT = serverNameGO.GetComponent<RectTransform>();
        serverNameRT.pivot = new Vector2(1f, 1f);
        serverNameRT.anchorMin = new Vector2(0f, 1f);
        serverNameRT.anchorMax = new Vector2(1f, 1f);
        serverNameRT.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Top, 0, 54);

        //Text
        serverName = serverNameGO.GetComponentInChildren<TextMeshProUGUI>();
        serverName.alignment = TextAlignmentOptions.Center;
        serverName.textWrappingMode = TextWrappingModes.Normal;
        serverName.fontSize = 22;
        serverName.text = Locale.SERVER_BROWSER__INFO_TITLE;// "Server Browser Info";

        /* 
         * Setup server details
         */

        // Create new ScrollRect object
        GameObject viewport = serverScroll.FindChildByName("Viewport");
        serverScroll.transform.SetParent(serverWindowGO.transform, false);

        // Positioning ScrollRect
        RectTransform serverScrollRT = serverScroll.GetComponent<RectTransform>();
        serverScrollRT.pivot = new Vector2(1f, 1f);
        serverScrollRT.anchorMin = new Vector2(0f, 1f);
        serverScrollRT.anchorMax = new Vector2(1f, 1f);
        serverScrollRT.localEulerAngles = Vector3.zero;
        serverScrollRT.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Top, 54, 400);
        serverScrollRT.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Left, 0, serverNameGO.GetComponent<RectTransform>().rect.width);

        RectTransform viewportRT = viewport.GetComponent<RectTransform>();

        // Assign Viewport to ScrollRect
        ScrollRect scrollRect = serverScroll.GetComponent<ScrollRect>();
        scrollRect.viewport = viewportRT;

        // Create Content
        GameObject.Destroy(serverScroll.FindChildByName("GRID VIEW").gameObject);
        GameObject content = new("Content", typeof(RectTransform), typeof(ContentSizeFitter), typeof(VerticalLayoutGroup));
        detailsContent = content.transform;
        detailsContent.SetParent(viewport.transform, false);
        ContentSizeFitter contentSF = content.GetComponent<ContentSizeFitter>();
        contentSF.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        VerticalLayoutGroup contentVLG = content.GetComponent<VerticalLayoutGroup>();
        contentVLG.childControlWidth = true;
        contentVLG.childControlHeight = true;
        RectTransform contentRT = content.GetComponent<RectTransform>();
        contentRT.pivot = new Vector2(0f, 1f);
        contentRT.anchorMin = new Vector2(0f, 1f);
        contentRT.anchorMax = new Vector2(1f, 1f);
        contentRT.offsetMin = Vector2.zero;
        contentRT.offsetMax = Vector2.zero;
        scrollRect.content = contentRT;
        contentRT.localPosition = new Vector3(contentRT.localPosition.x + 10, contentRT.localPosition.y, contentRT.localPosition.z);

        // Create TextMeshProUGUI object
        GameObject textGO = new("Details Text", typeof(TextMeshProUGUI));
        textGO.transform.SetParent(contentRT.transform, false);
        detailsPane = textGO.GetComponent<TextMeshProUGUI>();
        detailsPane.textWrappingMode = TextWrappingModes.Normal;
        detailsPane.fontSize = 18;
        detailsPane.text = Locale.Get(Locale.SERVER_BROWSER__INFO_CONTENT_KEY, [AUTO_REFRESH_TIME, REFRESH_MIN_TIME]);// "Welcome to Derail Valley Multiplayer Mod!<br><br>The server list refreshes automatically every 30 seconds, but you can refresh manually once every 10 seconds.";

        SetupModsGroup();

        // Adjust text RectTransform to fit content
        RectTransform textRT = textGO.GetComponent<RectTransform>();
        textRT.pivot = new Vector2(0.5f, 1f);
        textRT.anchorMin = new Vector2(0, 1);
        textRT.anchorMax = new Vector2(1, 1);
        textRT.offsetMin = new Vector2(0, -detailsPane.preferredHeight);
        textRT.offsetMax = new Vector2(0, 0);

        // Set content size to fit text
        contentRT.sizeDelta = new Vector2(contentRT.sizeDelta.x - 50, detailsPane.preferredHeight);

        // Update buttons on the multiplayer pane
        GameObject goDirectIP = this.gameObject.UpdateButton("ButtonTextIcon Overwrite", "ButtonTextIcon Manual", Locale.SERVER_BROWSER__MANUAL_CONNECT_KEY, null, Multiplayer.AssetIndex.multiplayerIcon);
        GameObject goJoin = this.gameObject.UpdateButton("ButtonTextIcon Save", "ButtonTextIcon Join", Locale.SERVER_BROWSER__JOIN_KEY, null, Multiplayer.AssetIndex.connectIcon);
        GameObject goRefresh = this.gameObject.UpdateButton("ButtonIcon Delete", "ButtonIcon Refresh", Locale.SERVER_BROWSER__REFRESH_KEY, null, Multiplayer.AssetIndex.refreshIcon);


        if (goDirectIP == null || goJoin == null || goRefresh == null)
        {
            Multiplayer.LogError("One or more buttons not found.");
            return;
        }

        // Set up event listeners
        buttonDirectIP = goDirectIP.GetComponent<ButtonDV>();
        buttonDirectIP.onClick.AddListener(DirectAction);

        buttonJoin = goJoin.GetComponent<ButtonDV>();
        buttonJoin.onClick.AddListener(JoinAction);

        GameObject goTestJoin = this.gameObject.UpdateButton("ButtonTextIcon Rename", "ButtonTextIcon TestJoin", Locale.SERVER_BROWSER__TEST_JOIN_KEY, null, Multiplayer.AssetIndex.connectIcon);
        if (goTestJoin != null)
        {
            buttonTestJoin = goTestJoin.GetComponent<ButtonDV>();
            buttonTestJoin.onClick.AddListener(TestJoinAction);
        }
        else
        {
            Multiplayer.LogWarning("Test Join button could not be created.");
        }

        buttonRefresh = goRefresh.GetComponent<ButtonDV>();
        buttonRefresh.onClick.AddListener(RefreshAction);

        //Lock out the join button until a server has been selected
        buttonJoin.ToggleInteractable(false);
        buttonTestJoin?.ToggleInteractable(false);
    }

    private void SetupServerBrowser()
    {
        GameObject GridviewGO = this.FindChildByName("Scroll View").FindChildByName("GRID VIEW");

        //Disable before we make any changes
        GridviewGO.SetActive(false);


        //load our custom controller
        SaveLoadGridView slgv = GridviewGO.GetComponent<SaveLoadGridView>();
        serverGridView = GridviewGO.AddComponent<ServerBrowserGridView>();

        //grab the original prefab
        slgv.viewElementPrefab.SetActive(false);
        serverGridView.viewElementPrefab = Instantiate(slgv.viewElementPrefab);
        slgv.viewElementPrefab.SetActive(true);

        //Remove original controller
        GameObject.Destroy(slgv);

        //Don't forget to re-enable!
        GridviewGO.SetActive(true);
        serverGridView.Clear();
    }

    private void SetupModsGroup()
    {
        ManualController manualController = MainMenuControllerPatch.MainMenuControllerInstance.GetComponentInChildren<ManualController>(true);
        if (manualController == null)
        {
            Multiplayer.LogError("SetupModsGroup() ManualController not found");
            return;
        }

        navigationButtonPrefab = manualController.navigationButtonPrefab;

        elementRequiredMods = CreateModElement($"{FORMAT_ALPHA}{Locale.SERVER_BROWSER__REQUIRED_MODS}");
        elementRequiredMods.name = "Required Mods";
        elementRequiredMods.Collapse(true);

        elementExtraMods = CreateModElement($"{FORMAT_ALPHA}{Locale.SERVER_BROWSER__EXTRA_MODS}");
        elementExtraMods.name = "Extra Mods";
        elementExtraMods.Collapse(true);
    }

    private CollapsibleElement CreateModElement(string label, CollapsibleElement parent = null)
    {
        // Container for required mods
        RectTransform rt = Instantiate(navigationButtonPrefab, detailsContent).GetComponent<RectTransform>();

        CollapsibleElement element = rt.GetComponent<CollapsibleElement>();
        CollapsibleElementVisualController controller = rt.GetComponent<CollapsibleElementVisualController>();

        controller.categoryTextColor = Color.white;
        controller.articleTextColor = Color.white;
        controller.collapseIndicatorImage.color = new(1f, 1f, 1f, 0x50 / 255f);

        element.SetText(label);

        if (parent != null)
        {
            var last = parent.childElements.LastOrDefault() ?? parent;
            element.transform.SetSiblingIndex(last.transform.GetSiblingIndex() + 1);
            parent.AddChild(element);

            // Remove the Button to allow the hyperlink handler to work
            Component.Destroy(element.GetComponentInChildren<ButtonDV>(true));

            //// Enable hyperlink parsing
            HyperlinkHandler modHyperlinkHandler = controller.elementText.GetOrAddComponent<HyperlinkHandler>();
            modHyperlinkHandler.linkColor = new UnityEngine.Color(0.302f, 0.651f, 1f); // #4DA6FF
            modHyperlinkHandler.linkHoverColor = new UnityEngine.Color(0.498f, 0.749f, 1f); // #7FBFFF
            modHyperlinkHandler.ApplyLinkStyling();
        }

        return element;
    }

    private void ClearModElements(CollapsibleElement parent)
    {
        if (parent == null)
            return;

        parent.Collapse(true);

        if (parent.childElements.Count == 0)
            return;

        foreach (var element in parent.childElements)
            GameObject.Destroy(element.gameObject);

        parent.childElements.Clear();
    }

    private void CollapsibleElementClicked(CollapsibleElement element)
    {
        element.Toggle();
    }

    private void SetupListeners(bool on)
    {
        if (on)
        {
            serverGridView.SelectedIndexChanged += this.OnSelectedIndexChanged;
            elementRequiredMods.CollapsibleElementClicked += CollapsibleElementClicked;
            elementExtraMods.CollapsibleElementClicked += CollapsibleElementClicked;
        }
        else
        {
            serverGridView.SelectedIndexChanged -= this.OnSelectedIndexChanged;
            elementRequiredMods.CollapsibleElementClicked -= CollapsibleElementClicked;
            elementExtraMods.CollapsibleElementClicked -= CollapsibleElementClicked;
        }
    }
    #endregion

    #region UI callbacks
    private void RefreshAction()
    {
        if (serverRefreshing)
            return;

        remoteServers.Clear();

        serverRefreshing = true;
        buttonRefresh.ToggleInteractable(false);

        pendingRefreshOperations = 1;
        StartCoroutine(FetchPublicLobbyServers());

        if (SteamworksUtils.HasFullMultiplayerAccess())
        {
            pendingRefreshOperations++;
            StartCoroutine(ListActiveLobbiesWithTimeout());
        }
    }

    private void CompleteRefreshOperation(string source)
    {
        pendingRefreshOperations--;
        Multiplayer.LogDebug(() => $"Server browser refresh step finished ({source}), pending: {pendingRefreshOperations}");

        // Show HTTP results immediately; do not wait for Steam lobby query to finish.
        RefreshGridView();

        if (pendingRefreshOperations <= 0)
            remoteRefreshComplete = true;
    }

    private static string GetLobbyServerBaseAddress()
    {
        string baseAddress = Multiplayer.Settings.LobbyServerAddress?.TrimEnd('/') ?? string.Empty;
        return string.IsNullOrEmpty(baseAddress) ? "https://dv.mineit.space" : baseAddress;
    }

    private IEnumerator FetchPublicLobbyServers()
    {
        string baseAddress = GetLobbyServerBaseAddress();
        string uri = $"{baseAddress}/list_game_servers";
        Multiplayer.Log($"Fetching public server list from {uri}");

        using UnityWebRequest webRequest = UnityWebRequest.Get(uri);
        webRequest.redirectLimit = 5;
        webRequest.timeout = (int)HTTP_LOBBY_TIMEOUT_SECONDS;
        webRequest.downloadHandler = new DownloadHandlerBuffer();

        yield return webRequest.SendWebRequest();

        if (!IsWebRequestSuccessful(webRequest))
        {
            Multiplayer.LogError($"FetchPublicLobbyServers() failed: {webRequest.responseCode} {webRequest.error}\r\n{webRequest.downloadHandler?.text}");
            CompleteRefreshOperation("http-lobby-failed");
            yield break;
        }

        int httpServerCount = 0;
        try
        {
            JArray entries = JArray.Parse(webRequest.downloadHandler.text);
            foreach (JToken entry in entries)
            {
                try
                {
                    LobbyServerData server = LobbyServerData.FromLobbyListEntry(entry);
                    if (server == null)
                        continue;

                    remoteServers.Add(server);
                    httpServerCount++;
                }
                catch (Exception ex)
                {
                    Multiplayer.LogWarning($"Skipped malformed lobby entry: {ex.Message}");
                }
            }

            Multiplayer.Log($"Fetched {httpServerCount} public lobby servers.");
        }
        catch (Exception ex)
        {
            Multiplayer.LogError($"FetchPublicLobbyServers() failed to parse response.\r\n{ex.Message}");
        }

        CompleteRefreshOperation("http-lobby");
    }

    private static bool IsWebRequestSuccessful(UnityWebRequest webRequest)
    {
#if UNITY_2020_1_OR_NEWER
        return webRequest.result == UnityWebRequest.Result.Success;
#else
        return !webRequest.isNetworkError && !webRequest.isHttpError;
#endif
    }

    private IEnumerator ListActiveLobbiesWithTimeout()
    {
        Task listTask = ListActiveLobbiesAsync();
        float start = Time.realtimeSinceStartup;

        while (!listTask.IsCompleted && Time.realtimeSinceStartup - start < STEAM_LOBBY_TIMEOUT_SECONDS)
            yield return null;

        if (!listTask.IsCompleted)
            Multiplayer.LogWarning("Steam lobby list timed out — public HTTP servers are still shown.");

        CompleteRefreshOperation("steam-lobby");
    }

    private void JoinAction()
    {
        if (selectedServer == null || connectionState != ConnectionState.NotConnected)
            return;

        if (!testJoinAttempt)
            Multiplayer.Settings.TestJoinMode = false;

        buttonDirectIP.ToggleInteractable(false);
        buttonJoin.ToggleInteractable(false);
        buttonTestJoin?.ToggleInteractable(false);

        //not making a direct connection
        direct = false;
        portNumber = selectedServer.port;

        var lobby = GetLobbyFromServer(selectedServer);
        if (lobby != null)
        {
            selectedLobby = (Lobby)lobby;
            _ = JoinLobby((Lobby)selectedLobby);
            return;
        }

        if (IsHttpLobbyServer(selectedServer))
        {
            JoinHttpLobbyServer(selectedServer);
            return;
        }

        Multiplayer.LogWarning($"JoinAction called but server is not joinable: {selectedServer.id}");
        AttemptFail();
    }

    private void TestJoinAction()
    {
        if (selectedServer == null || connectionState != ConnectionState.NotConnected)
            return;

        Multiplayer.Log("Starting test join (mod compatibility checks bypassed on client)");
        testJoinAttempt = true;
        Multiplayer.Settings.TestJoinMode = true;
        JoinAction();
    }

    private void ClearTestJoinAttempt()
    {
        if (!testJoinAttempt)
            return;

        testJoinAttempt = false;
        Multiplayer.Settings.TestJoinMode = false;
    }

    private static bool IsHttpLobbyServer(IServerBrowserGameDetails server)
    {
        return server != null &&
               !string.IsNullOrEmpty(server.id) &&
               !ulong.TryParse(server.id, out _);
    }

    private void JoinHttpLobbyServer(IServerBrowserGameDetails server)
    {
        address = SelectConnectionAddress(server);
        portNumber = NormalizePort(server.port);

        if (string.IsNullOrEmpty(address) || portNumber < MIN_PORT || portNumber > MAX_PORT)
        {
            Multiplayer.LogWarning($"JoinHttpLobbyServer() invalid endpoint. Address: {address}, Port: {portNumber}");
            AttemptFail();
            return;
        }

        joinedLobby = null;
        selectedLobby = null;

        if (server.HasPassword)
        {
            connectionState = ConnectionState.AwaitingPassword;
            ShowPasswordPopup();
        }
        else
        {
            password = string.Empty;
            InitiateConnection();
        }
    }

    private void DirectAction()
    {
        if (connectionState != ConnectionState.NotConnected)
            return;

        buttonDirectIP.ToggleInteractable(false);
        buttonJoin.ToggleInteractable(false);

        //making a direct connection
        direct = true;
        password = null;

        ShowIpPopup();
    }

    private void OnSelectedIndexChanged(MPGridView<IServerBrowserGameDetails> gridView)
    {
        if (serverRefreshing)
            return;

        selectedServer = gridView.SelectedItem;
        if (selectedServer != null && incompatibleMods == false)
        {
            UpdateDetailsPane();

            // Check if we can connect to this server
            Multiplayer.Log($"Server: \"{selectedServer.GameVersion}\" \"{selectedServer.MultiplayerVersion}\"");
            Multiplayer.Log($"Client: \"{MainMenuControllerPatch.MenuProvider.BuildVersionString}\" \"{Multiplayer.Ver}\"");
            Multiplayer.Log($"Result: \"{selectedServer.GameVersion == MainMenuControllerPatch.MenuProvider.BuildVersionString}\" \"{selectedServer.MultiplayerVersion == Multiplayer.Ver}\"");

            bool canConnect = selectedServer.GameVersion == MainMenuControllerPatch.MenuProvider.BuildVersionString &&
                              selectedServer.MultiplayerVersion == Multiplayer.Ver &&
                              (SteamworksUtils.HasFullMultiplayerAccess() || IsHttpLobbyServer(selectedServer)) &&
                              selectedServerModsOk;

            bool canTestJoin = selectedServer.GameVersion == MainMenuControllerPatch.MenuProvider.BuildVersionString &&
                               selectedServer.MultiplayerVersion == Multiplayer.Ver &&
                               (SteamworksUtils.HasFullMultiplayerAccess() || IsHttpLobbyServer(selectedServer));

            buttonJoin.ToggleInteractable(canConnect);
            buttonTestJoin?.ToggleInteractable(canTestJoin);
        }
        else
        {
            buttonJoin.ToggleInteractable(false);
            buttonTestJoin?.ToggleInteractable(false);
        }
    }

    private void UpdateElement(IServerBrowserGameDetails element)
    {
        int index = serverGridView.IndexOf(element);

        if (index >= 0)
        {
            var viewElement = serverGridView.GetElementAt(index) as ServerBrowserElement;
            viewElement?.UpdateView();
        }
    }
    #endregion

    private void UpdateDetailsPane()
    {
        StringBuilder details = new();

        if (selectedServer != null)
        {
            serverName.text = selectedServer.Name;

            // Note: built-in localisations have a trailing colon e.g. 'Game mode:'

            details.Append(FORMAT_ALPHA + LocalizationAPI.L("launcher/game_mode", []) + "</color> " + LobbyServerData.GetGameModeFromInt(selectedServer.GameMode) + "<br>");
            details.Append(FORMAT_ALPHA + LocalizationAPI.L("launcher/difficulty", []) + "</color> " + LobbyServerData.GetDifficultyFromInt(selectedServer.Difficulty) + "<br>");
            details.Append(FORMAT_ALPHA + LocalizationAPI.L("launcher/in_game_time_passed", []) + "</color> " + selectedServer.TimePassed + "<br>");
            details.Append(FORMAT_ALPHA + Locale.SERVER_BROWSER__PLAYERS + ":</color> " + selectedServer.CurrentPlayers + '/' + selectedServer.MaxPlayers + "<br>");
            details.Append(FORMAT_ALPHA + Locale.SERVER_BROWSER__PASSWORD_REQUIRED + ":</color> " + (selectedServer.HasPassword ? Locale.SERVER_BROWSER__PASSWORD_REQUIRED_YES : Locale.SERVER_BROWSER__PASSWORD_REQUIRED_NO) + "<br>");
            details.Append(FORMAT_ALPHA + Locale.SERVER_BROWSER__GAME_VERSION + ":</color> " + (selectedServer.GameVersion != MainMenuControllerPatch.MenuProvider.BuildVersionString ? "<color=\"red\">" : "") + selectedServer.GameVersion + "</color><br>");

            details.Append(selectedServer.ServerDetails);

            if (selectedServer.ServerDetails != null && selectedServer.ServerDetails.Length > 0)
                details.Append("<br>");

            detailsPane.text = details.ToString();

            // Build mod lists
            ClearModElements(elementRequiredMods);
            ClearModElements(elementExtraMods);

            var localMods = ModCompatibilityManager.Instance.GetLocalMods();

            bool requiredModsOk = BuildServerMods(selectedServer.RequiredMods, localMods);
            bool localModsOk = BuildLocalMods(localMods);
            selectedServerModsOk = requiredModsOk && localModsOk;

            if (!selectedServerModsOk)
                details.Append($"<br>{FORMAT_ALPHA}{Locale.SERVER_BROWSER__TEST_JOIN_HINT}</color>");
        }
        else
        {
            serverName.text = Locale.SERVER_BROWSER__INFO_TITLE;// "Server Browser Info";
            detailsPane.text = SteamworksUtils.IsLimitedMode
                ? Locale.MAIN_MENU__LIMITED_MODE_BROWSER_INFO
                : Locale.Get(Locale.SERVER_BROWSER__INFO_CONTENT_KEY, [AUTO_REFRESH_TIME, REFRESH_MIN_TIME]);// "Welcome to Derail Valley Multiplayer Mod!<br><br>The server list refreshes automatically every 30 seconds, but you can refresh manually once every 10 seconds.";

            ClearModElements(elementRequiredMods);
            ClearModElements(elementExtraMods);
        }

    }

    /// <summary>
    /// Validates the client has all required mods for the server and the versions match.
    /// Populates the mod details list.
    /// </summary>
    /// <param name="serverMods"></param>
    /// <param name="localMods"></param>
    /// <param name="modDetails"></param>
    /// <returns>true if all required mods are present and have correct versions, false if any mods are missing or there is a version mismatch.</returns>
    private bool BuildServerMods(ModInfo[] serverMods, ModInfo[] localMods)
    {
        bool modsOk = true;

        if (serverMods == null || localMods == null)
        {
            Multiplayer.LogWarning("BuildServerMods() called with null serverMods or localMods");
            return false;
        }

        if (selectedServer.RequiredMods != null && selectedServer.RequiredMods.Length > 0)
        {
            Multiplayer.LogDebug(() => $"Parsed {serverMods?.Length} mods from server \"{selectedServer?.Name}\"");

            foreach (var mod in serverMods)
            {
                ModInfo modMatch = localMods.FirstOrDefault(l => l.Id == mod.Id);

                Multiplayer.LogDebug(() => $"Checking mod \"{mod.Id}\" v\"{mod.Version}\" - Found: \"{modMatch.Id}\" v\"{modMatch.Version}\"");

                bool modFound = modMatch.Id == mod.Id;
                bool modVersionMatch = modFound && modMatch.Version == mod.Version;

                modsOk &= modVersionMatch;

                string status;
                if (modFound && modVersionMatch)
                    status = $"<color=\"green\">{Locale.SERVER_BROWSER__OK}</color>";
                else if (modFound && !modVersionMatch)
                    status = $"<color=\"red\">{Locale.SERVER_BROWSER__MISMATCH}</color>";
                else
                    status = $"<color=\"red\">{Locale.SERVER_BROWSER__MISSING}</color>";

                var link = !string.IsNullOrEmpty(mod.Url) ? $"<link=\"{mod.Url}\">{mod.Id}</link>" : mod.Id;

                var element = CreateModElement(mod.Id, elementRequiredMods);
                element.isLeaf = true;
                element.SetText($"{link} ({mod.Version}) - {status}</color>");
            }

            elementRequiredMods.Expand(false);

            if (modsOk)
            {
                elementRequiredMods.Collapse(false);
                elementExtraMods.SetText($"{FORMAT_ALPHA}{Locale.SERVER_BROWSER__REQUIRED_MODS}: {Locale.SERVER_BROWSER__OK}");
            }
            else
            {
                elementRequiredMods.SetText($"{FORMAT_ALPHA}{Locale.SERVER_BROWSER__REQUIRED_MODS}");
            }
        }

        return modsOk;
    }

    /// <summary>
    /// Validates the client does not have any mods that the server is not running and does not have any mods incompatible with Multiplayer.
    /// Populates the mod details list.
    /// </summary>
    /// <param name="serverMods"></param>
    /// <param name="localMods"></param>
    /// <param name="modDetails"></param>
    /// <returns>true if there are no conflicting mods, false if any mods can not be used with this server.</returns>
    private bool BuildLocalMods(ModInfo[] localMods)
    {
        bool modsOk = true;

        if (localMods == null || selectedServer?.RequiredMods == null)
        {
            Multiplayer.LogWarning($"BuildLocalMods() localMods is null: {localMods == null}, requiredMods is null: {selectedServer?.RequiredMods == null}");
            return false;
        }

        var extraMods = localMods.Where(l => !selectedServer.RequiredMods.Any(m => m.Id == l.Id)).ToArray();
        Multiplayer.LogDebug(() => $"Found {extraMods.Length} extra mods on client for server \"{selectedServer.Name}\"");

        if (extraMods.Length > 0)
        {
            string status;
            foreach (var mod in extraMods)
            {
                var compatibility = ModCompatibilityManager.Instance.GetCompatibility(mod);
                if (compatibility == MultiplayerCompatibility.Incompatible)
                {
                    status = $"<color=\"red\">{Locale.SERVER_BROWSER__INCOMPATIBLE}</color>";
                    modsOk = false;
                }
                else if (compatibility == MultiplayerCompatibility.Undefined || compatibility == MultiplayerCompatibility.All)
                {
                    status = $"<color=\"red\">{Locale.SERVER_BROWSER__EXTRA_MOD}</color>";
                    modsOk = false;
                }
                else
                {
                    status = $"<color=\"green\">{Locale.SERVER_BROWSER__OK}</color>";
                }

                var element = CreateModElement(mod.Id, elementExtraMods);
                element.isLeaf = true;
                element.SetText($"{mod.Id} ({mod.Version}) - {status}");
            }

            elementExtraMods.Expand(false);

            if (modsOk)
            {
                elementExtraMods.Collapse(false);
                elementExtraMods.SetText($"{FORMAT_ALPHA}{Locale.SERVER_BROWSER__EXTRA_MODS}: {Locale.SERVER_BROWSER__OK}");
            }
            else
            {
                elementExtraMods.SetText($"{FORMAT_ALPHA}{Locale.SERVER_BROWSER__EXTRA_MODS}");
            }
        }

        return modsOk;
    }

    private void ShowIpPopup()
    {
        var popup = MainMenuThingsAndStuff.Instance.ShowRenamePopup();
        if (popup == null)
        {
            Multiplayer.LogError("Popup not found.");
            return;
        }

        popup.labelTMPro.text = Locale.SERVER_BROWSER__IP;
        popup.GetComponentInChildren<TMP_InputField>().text = Multiplayer.Settings.LastRemoteIP;

        popup.Closed += result =>
        {
            if (result.closedBy == PopupClosedByAction.Abortion)
            {
                buttonDirectIP.ToggleInteractable(true);
                OnSelectedIndexChanged(serverGridView); //re-enable the join button if a valid gridview item is selected
                return;
            }

            if (!IPAddress.TryParse(result.data, out IPAddress parsedAddress))
            {
                string inputUrl = result.data;

                if (!inputUrl.StartsWith("http://") && !inputUrl.StartsWith("https://"))
                {
                    inputUrl = "http://" + inputUrl;
                }

                bool isValidURL = Uri.TryCreate(inputUrl, UriKind.Absolute, out Uri uriResult)
                  && (uriResult.Scheme == Uri.UriSchemeHttp || uriResult.Scheme == Uri.UriSchemeHttps);

                if (isValidURL)
                {
                    string domainName = ExtractDomainName(result.data);
                    try
                    {
                        IPHostEntry hostEntry = Dns.GetHostEntry(domainName);
                        IPAddress[] addresses = hostEntry.AddressList;

                        if (addresses.Length > 0)
                        {
                            string address2 = addresses[0].ToString();

                            address = address2;
                            Multiplayer.Log(address);

                            ShowPortPopup();
                            return;
                        }
                    }
                    catch (Exception ex)
                    {
                        Multiplayer.LogError($"An error occurred: {ex.Message}");
                    }
                }

                MainMenuThingsAndStuff.Instance.ShowOkPopup(Locale.SERVER_BROWSER__IP_INVALID, ShowIpPopup);
            }
            else
            {
                if (parsedAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                    connectionState = ConnectionState.AttemptingIPv4;
                else
                    connectionState = ConnectionState.AttemptingIPv6;

                address = result.data;
                ShowPortPopup();
            }
        };
    }

    private void ShowPortPopup()
    {

        var popup = MainMenuThingsAndStuff.Instance.ShowRenamePopup();
        if (popup == null)
        {
            Multiplayer.LogError("Popup not found.");
            return;
        }

        popup.labelTMPro.text = Locale.SERVER_BROWSER__PORT;
        popup.GetComponentInChildren<TMP_InputField>().text = $"{Multiplayer.Settings.LastRemotePort}";
        popup.GetComponentInChildren<TMP_InputField>().contentType = TMP_InputField.ContentType.IntegerNumber;
        popup.GetComponentInChildren<TMP_InputField>().characterLimit = MAX_PORT_LEN;

        popup.Closed += result =>
        {
            if (result.closedBy == PopupClosedByAction.Abortion)
            {
                buttonDirectIP.ToggleInteractable(true);
                return;
            }

            if (!int.TryParse(result.data, out portNumber) || portNumber < MIN_PORT || portNumber > MAX_PORT)
            {
                MainMenuThingsAndStuff.Instance.ShowOkPopup(Locale.SERVER_BROWSER__PORT_INVALID, ShowIpPopup);
            }
            else
            {
                portNumber = NormalizePort(portNumber);
                ShowPasswordPopup();
            }
        };
    }

    private void ShowPasswordPopup()
    {
        var popup = MainMenuThingsAndStuff.Instance.ShowRenamePopup();
        if (popup == null)
        {
            Multiplayer.LogError("Popup not found.");
            return;
        }

        popup.labelTMPro.text = Locale.SERVER_BROWSER__PASSWORD;

        //direct IP connection
        if (direct)
        {
            //Prefill with stored password
            popup.GetComponentInChildren<TMP_InputField>().text = Multiplayer.Settings.LastRemotePassword;

            //Set us up to allow a blank password
            DestroyImmediate(popup.GetComponentInChildren<PopupTextInputFieldController>());
            popup.GetOrAddComponent<PopupTextInputFieldControllerNoValidation>();
        }

        popup.Closed += result =>
        {
            if (result.closedBy == PopupClosedByAction.Abortion)
            {
                AttemptFail();
                return;
            }

            password = result.data;

            if (direct)
            {
                //store params for later
                Multiplayer.Settings.LastRemoteIP = address;
                Multiplayer.Settings.LastRemotePort = portNumber;
                Multiplayer.Settings.LastRemotePassword = result.data;
            }

            InitiateConnection();
        };
    }

    public void ShowConnectingPopup()
    {
        var popup = MainMenuThingsAndStuff.Instance.ShowOkPopup();

        if (popup == null)
        {
            Multiplayer.LogError("ShowConnectingPopup() Popup not found.");
            return;
        }

        connectingPopup = popup;

        Localize loc = popup.positiveButton.GetComponentInChildren<Localize>();
        loc.key = "cancel";
        loc.UpdateLocalization();


        popup.labelTMPro.text = $"Connecting, please wait..."; //to be localised

        popup.Closed += (PopupResult result) =>
        {
            connectionState = ConnectionState.Aborted;
        };

    }

    #region workflow
    private void UpdatePings()
    {
        if (SteamworksUtils.HasFullMultiplayerAccess())
            UpdatePingsSteam();

        UpdatePingsDirect();
    }

    private void UpdatePingsDirect()
    {
        foreach (IServerBrowserGameDetails server in serverGridView.Items)
        {
            if (server is not LobbyServerData lobbyServer)
                continue;

            if (ulong.TryParse(server.id, out _))
                continue;

            string ipv4 = GetPingIpv4(lobbyServer);
            if (string.IsNullOrEmpty(ipv4) && string.IsNullOrEmpty(lobbyServer.ipv6))
                continue;

            pingClient?.SendPing(lobbyServer.id, ipv4, lobbyServer.ipv6, NormalizePort(lobbyServer.port));
        }
    }

    private void OnDirectPingResult(string serverId, int ping)
    {
        IServerBrowserGameDetails server = serverGridView.Items.FirstOrDefault(s => s.id == serverId);
        if (server == null)
            return;

        server.Ping = ping;
        UpdateElement(server);
    }

    private static int NormalizePort(int port)
    {
        return port is >= MIN_PORT and <= MAX_PORT ? port : DEFAULT_PORT;
    }

    private static string SelectConnectionAddress(IServerBrowserGameDetails server)
    {
        if (!string.IsNullOrEmpty(server.LocalIPv4) && NetworkAddressUtils.IsOnSameLAN(server.LocalIPv4))
            return server.LocalIPv4;

        if (!string.IsNullOrEmpty(server.ipv4))
            return server.ipv4;

        return server.ipv6;
    }

    private static string GetPingIpv4(LobbyServerData server)
    {
        if (!string.IsNullOrEmpty(server.LocalIPv4) && NetworkAddressUtils.IsOnSameLAN(server.LocalIPv4))
            return server.LocalIPv4;

        return server.ipv4;
    }

    private void InitiateConnection()
    {

        Multiplayer.Log($"Initiating connection. Direct: {direct}, Address: {address}, Port: {portNumber}, Lobby: {selectedLobby?.Id.ToString()}");

        attempt = 0;
        triedLocalIpv4Fallback = false;
        triedIpv6Fallback = false;
        ShowConnectingPopup();

        if (!direct && joinedLobby != null)
        {
            connectionState = ConnectionState.AttemptingSteamRelay;
            string hostId = ((Lobby)joinedLobby).Owner.Id.Value.ToString();
            NetworkLifecycle.Instance.StartClient(hostId, -1, password, false, OnDisconnect);
            return;
        }

        Multiplayer.Log($"AttemptConnection address: {address}");

        if (IPAddress.TryParse(address, out IPAddress IPaddress))
        {
            Multiplayer.Log($"AttemptConnection tryParse: {IPaddress.AddressFamily}");

            if (IPaddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
            {
                AttemptIPv4();
            }
            else if (IPaddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
            {
                AttemptIPv6();
            }
        }
        else
        {
            Multiplayer.LogError($"IP address invalid: {address}");
            AttemptFail();
        }
    }

    private void AttemptIPv6()
    {
        Multiplayer.Log($"AttemptIPv6() {address}");

        if (connectionState == ConnectionState.Aborted)
            return;

        attempt++;
        if (connectingPopup != null)
            connectingPopup.labelTMPro.text = $"Connecting, please wait...\r\nAttempt: {attempt}";

        Multiplayer.Log($"AttemptIPv6() starting attempt");
        connectionState = ConnectionState.AttemptingIPv6;
        SingletonBehaviour<NetworkLifecycle>.Instance.StartClient(address, portNumber, password, false, OnDisconnect);

    }

    //private void AttemptIPv6Punch()
    //{
    //    Multiplayer.Log($"AttemptIPv6Punch() {address}");

    //    if (connectionState == ConnectionState.Aborted)
    //        return;

    //    attempt++;
    //    if (connectingPopup != null)
    //        connectingPopup.labelTMPro.text = $"Connecting, please wait...\r\nAttempt: {attempt}";

    //    //punching not implemented we'll just try again for now
    //    connectionState = ConnectionState.AttemptingIPv6Punch;
    //    SingletonBehaviour<NetworkLifecycle>.Instance.StartClient(address, portNumber, password, false, OnDisconnect);

    //}
    private void AttemptIPv4()
    {
        Multiplayer.Log($"AttemptIPv4() {address}, {connectionState}");

        if (connectionState == ConnectionState.Aborted)
            return;

        attempt++;
        if (connectingPopup != null)
            connectingPopup.labelTMPro.text = $"Connecting, please wait...\r\nAttempt: {attempt}";

        if (!direct)
        {
            if (selectedServer.ipv4 == null || selectedServer.ipv4 == string.Empty)
            {
                AttemptFail();
                return;
            }

            address = selectedServer.ipv4;
        }

        Multiplayer.Log($"AttemptIPv4() {address}");

        if (IPAddress.TryParse(address, out IPAddress IPaddress))
        {
            Multiplayer.Log($"AttemptIPv4() TryParse passed");
            if (IPaddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
            {
                Multiplayer.Log($"AttemptIPv4() starting attempt");
                connectionState = ConnectionState.AttemptingIPv4;
                SingletonBehaviour<NetworkLifecycle>.Instance.StartClient(address, portNumber, password, false, OnDisconnect);
                return;
            }
        }

        Multiplayer.Log($"AttemptIPv4() TryParse failed");
        AttemptFail();
        string message = "Host Unreachable";
        MainMenuThingsAndStuff.Instance.ShowOkPopup(message, () => { });
    }

    //private void AttemptIPv4Punch()
    //{
    //    Multiplayer.Log($"AttemptIPv4Punch() {address}");

    //    if (connectionState == ConnectionState.Aborted)
    //        return;

    //    attempt++;
    //    if (connectingPopup != null)
    //        connectingPopup.labelTMPro.text = $"Connecting, please wait...\r\nAttempt: {attempt}";

    //    //punching not implemented we'll just try again for now
    //    connectionState = ConnectionState.AttemptingIPv4Punch;
    //    SingletonBehaviour<NetworkLifecycle>.Instance.StartClient(address, portNumber, password, false, OnDisconnect);
    //}

    private void AttemptFail()
    {
        ClearTestJoinAttempt();
        connectionState = ConnectionState.Failed;

        if (connectingPopup != null)
        {
            connectingPopup.RequestClose(PopupClosedByAction.Abortion, null);
            connectingPopup = null;  // Clear the reference
        }

        joinedLobby?.Leave();
        joinedLobby = null;

        if (gameObject != null && gameObject.activeInHierarchy)
        {
            if (serverGridView != null)
                OnSelectedIndexChanged(serverGridView);

            if (buttonDirectIP != null && buttonDirectIP.gameObject != null)
                buttonDirectIP.ToggleInteractable(true);

            if (buttonTestJoin != null && buttonTestJoin.gameObject != null)
                buttonTestJoin.ToggleInteractable(true);
        }

        StartCoroutine(ResetConnectionState());
    }

    private IEnumerator ResetConnectionState()
    {
        yield return new WaitForSeconds(1.0f);
        connectionState = ConnectionState.NotConnected;
    }

    private void OnDisconnect(DisconnectReason reason, string message)
    {
        Multiplayer.Log($"Disconnected due to: {reason}, \"{message}\"");

        ClearTestJoinAttempt();

        if (TryRetryWithAlternateAddress(reason))
            return;

        string displayMessage = !string.IsNullOrEmpty(message)
            ? message
            : GetDisplayMessageForDisconnect(reason);

        if (reason is DisconnectReason.ConnectionFailed or DisconnectReason.Timeout or DisconnectReason.NetworkUnreachable)
        {
            displayMessage += $"\n\n{address}:{portNumber}";
            if (SteamworksUtils.IsLimitedMode)
                displayMessage += $"\n\n{Locale.DISCONN_REASON__HOST_UNREACHABLE_LIMITED_HINT}";
        }

        Multiplayer.LogDebug(() => "OnDisconnect() Leaving Lobby");
        joinedLobby?.Leave();
        joinedLobby = null;

        connectionState = ConnectionState.NotConnected;
        AttemptFail();

        NetworkLifecycle.Instance.QueueMainMenuEvent(() =>
        {
            Multiplayer.LogDebug(() => "OnDisconnect() Queuing");
            MainMenuThingsAndStuff.Instance?.ShowOkPopup(displayMessage, () => { });
        });
    }

    private bool TryRetryWithAlternateAddress(DisconnectReason reason)
    {
        if (reason != DisconnectReason.ConnectionFailed &&
            reason != DisconnectReason.Timeout &&
            reason != DisconnectReason.NetworkUnreachable)
        {
            return false;
        }

        if (direct || selectedServer == null)
            return false;

        if (!triedLocalIpv4Fallback &&
            connectionState == ConnectionState.AttemptingIPv4 &&
            !string.IsNullOrEmpty(selectedServer.LocalIPv4) &&
            selectedServer.LocalIPv4 != address)
        {
            Multiplayer.Log($"Connection to {address} failed; retrying via LAN address {selectedServer.LocalIPv4}");
            triedLocalIpv4Fallback = true;
            address = selectedServer.LocalIPv4;
            connectionState = ConnectionState.NotConnected;
            AttemptIPv4();
            return true;
        }

        if (!triedIpv6Fallback &&
            connectionState == ConnectionState.AttemptingIPv4 &&
            !string.IsNullOrEmpty(selectedServer.ipv6))
        {
            Multiplayer.Log($"IPv4 connection failed; retrying via IPv6 {selectedServer.ipv6}");
            triedIpv6Fallback = true;
            address = selectedServer.ipv6;
            connectionState = ConnectionState.NotConnected;
            AttemptIPv6();
            return true;
        }

        return false;
    }

    private string GetDisplayMessageForDisconnect(DisconnectReason reason)
    {
        return reason switch
        {
            DisconnectReason.UnknownHost => Locale.DISCONN_REASON__UNKNOWN_HOST, //"Unknown Host",
            DisconnectReason.DisconnectPeerCalled => Locale.DISCONN_REASON__PLAYER_KICKED, //"Player Kicked",
            DisconnectReason.ConnectionFailed => Locale.DISCONN_REASON__HOST_UNREACHABLE, //"Host Unreachable",
            DisconnectReason.ConnectionRejected => Locale.DISCONN_REASON__REJECTED, //"Rejected!",
            DisconnectReason.RemoteConnectionClose => Locale.DISCONN_REASON__SHUTTING_DOWN, //"Server Shutting Down",
            DisconnectReason.Timeout => Locale.DISCONN_REASON__HOST_TIMED_OUT, //"Server Timed Out",
            _ => "Connection Failed"
        };
    }
    #endregion


    #region steam lobby
    private async Task ListActiveLobbiesAsync()
    {
        try
        {
            lobbies = await SteamMatchmaking.LobbyList.WithMaxResults(100)
                                                      .FilterDistanceWorldwide()
                                                      .WithSlotsAvailable(-1)
                                                      .RequestAsync();

            int steamLobbyCount = lobbies?.Length ?? 0;
            Multiplayer.LogDebug(() => $"ListActiveLobbies() lobbies found: {steamLobbyCount}");

            if (lobbies != null)
            {
                foreach (var lobby in lobbies)
                {
                    LobbyServerData server = SteamworksUtils.GetLobbyData(lobby);

                    server.id = lobby.Id.ToString();

                    server.CurrentPlayers = lobby.MemberCount;
                    server.MaxPlayers = lobby.MaxMembers;

                    remoteServers.Add(server);

                    Multiplayer.LogDebug(() => $"ListActiveLobbies() lobby {server.Name}, {lobby.MemberCount}/{lobby.MaxMembers}");
                }
            }

            Multiplayer.Log($"Fetched {steamLobbyCount} Steam lobbies.");
        }
        catch (Exception ex)
        {
            Multiplayer.LogError($"ListActiveLobbies() failed.\r\n{ex.Message}");
        }
    }

    private void UpdatePingsSteam()
    {
        foreach (var server in serverGridView.Items)
        {
            if (server is LobbyServerData lobbyServer)
            {
                if (ulong.TryParse(server.id, out ulong id))
                {
                    Lobby? lobby = lobbies.FirstOrDefault(l => l.Id.Value == id);
                    if (lobby != null)
                    {
                        string strLoc = ((Lobby)lobby).GetData(SteamworksUtils.LOBBY_NET_LOCATION_KEY);
                        NetPingLocation? location = NetPingLocation.TryParseFromString(strLoc);

                        if (location != null)
                        {
                            int estimatedPing = SteamNetworkingUtils.EstimatePingTo((NetPingLocation)location);
                            if (estimatedPing >= 0)
                                server.Ping = estimatedPing / 2;
                        }
                    }
                }

                UpdateElement(lobbyServer);
            }
        }
    }

    private Lobby? GetLobbyFromServer(IServerBrowserGameDetails server)
    {
        if (ulong.TryParse(server.id, out ulong id))
            return lobbies.FirstOrDefault(l => l.Id.Value == id);

        return null;
    }
    #endregion

    private void RefreshGridView()
    {
        // Get all active IDs
        List<string> activeIDs = remoteServers.Select(s => s.id).Distinct().ToList();

        // Remove servers that no longer exist
        for (int i = serverGridView.Items.Count - 1; i >= 0; i--)
        {
            if (!activeIDs.Contains(serverGridView.Items[i].id))
            {
                serverGridView.RemoveItemAt(i);
            }
        }

        Multiplayer.LogDebug(() => $"RefreshGridView() prepare to update/add, remoteServers count: {remoteServers.Count}");
        // Update existing servers and add new ones
        foreach (var server in remoteServers)
        {
            var existingServer = serverGridView.Items.FirstOrDefault(gv => gv.id == server.id);
            if (existingServer != null)
            {
                Multiplayer.LogDebug(() => $"RefreshGridView() updating server");
                // Update existing server
                existingServer.TimePassed = server.TimePassed;
                existingServer.CurrentPlayers = server.CurrentPlayers;
                existingServer.LocalIPv4 = server.LocalIPv4;
                existingServer.ipv4 = server.ipv4;
                existingServer.ipv6 = server.ipv6;
                existingServer.LastSeen = server.LastSeen;
            }
            else
            {
                Multiplayer.LogDebug(() => $"RefreshGridView() adding server");
                // Add new server
                serverGridView.AddItem(server);
            }
        }
    }

    private string ExtractDomainName(string input)
    {
        if (input.StartsWith("http://"))
        {
            input = input.Substring(7);
        }
        else if (input.StartsWith("https://"))
        {
            input = input.Substring(8);
        }

        int portIndex = input.IndexOf(':');
        if (portIndex != -1)
        {
            input = input.Substring(0, portIndex);
        }

        return input;
    }

    private async Task<bool> JoinLobby(Lobby lobby)
    {

        if (connectionState != ConnectionState.NotConnected)
        {
            Multiplayer.LogWarning($"Cannot join lobby while in state: {connectionState}");
            return false;
        }

        connectionState = ConnectionState.JoiningLobby;
        Multiplayer.Log($"Attempting to join lobby ({lobby.Id})");

        var joinResult = await lobby.Join();

        if (joinResult == RoomEnter.Success)
        {
            Multiplayer.Log($"Lobby joined ({lobby.Id})");

            joinedLobby = lobby;
            lobbyToJoin = null;

            string hasPass = lobby.GetData(SteamworksUtils.LOBBY_HAS_PASSWORD);
            Multiplayer.Log($"Lobby ({lobby.Id}) has password: {hasPass}");

            if (string.IsNullOrEmpty(hasPass) || hasPass == "False")
            {
                Multiplayer.Log($"Attempting connection...");
                InitiateConnection();
            }
            else
            {
                connectionState = ConnectionState.AwaitingPassword;
                Multiplayer.Log($"Prompting for password...");
                ShowPasswordPopup();
            }

            return true;
        }
        else
        {
            Multiplayer.LogDebug(() => "JoinLobby() Leaving Lobby");
            lobby.Leave();
            joinedLobby = null;
            Multiplayer.Log($"Failed to join lobby: {joinResult}");
            AttemptFail();
        }

        return false;
    }
}
