using DV.UI;
using DV.UIFramework;
using DVMP.UI;
using HarmonyLib;
using Multiplayer.Patches.MainMenu;
using Multiplayer.Utils;
using UnityEngine;

namespace DVMP.Patches;

[HarmonyPatch(typeof(RightPaneController))]
public static class DvmpRightPanePatch
{
    public static int UniversalMenuIndex { get; private set; }

    [HarmonyPatch("OnEnable")]
    [HarmonyPostfix]
    private static void OnEnablePostfix(RightPaneController __instance)
    {
        if (!DVMPMod.Settings.ShowUniversalInMainMenu)
            return;

        if (__instance.HasChildWithName("PaneRight Universal"))
            return;

        GameObject basePane = __instance.FindChildByName("PaneRight Load/Save");
        if (basePane == null)
        {
            DVMPMod.LogError("DVMP: base pane not found");
            return;
        }

        basePane.SetActive(false);
        GameObject universalPane = Object.Instantiate(basePane, basePane.transform.parent);
        basePane.SetActive(true);
        universalPane.name = "PaneRight Universal";

        Object.Destroy(universalPane.GetComponent<SaveLoadController>());
        Object.Destroy(universalPane.GetComponent<PlatformSpecificElements>());
        universalPane.AddComponent<UniversalServerBrowserPane>();

        __instance.menuController.controlledMenus.Add(universalPane.GetComponent<UIMenu>());
        UniversalMenuIndex = __instance.menuController.controlledMenus.Count - 1;

        if (DvmpMainMenuPatch.UniversalButton != null)
        {
            var req = DvmpMainMenuPatch.UniversalButton.GetComponent<UIMenuRequester>();
            if (req != null)
                req.requestedMenuIndex = UniversalMenuIndex;
        }

        DVMPMod.Log("Universal server browser pane registered");
    }
}

[HarmonyPatch(typeof(MainMenuController), "Awake")]
public static class DvmpMainMenuPatch
{
    public static GameObject UniversalButton { get; private set; }

    [HarmonyPostfix]
    private static void AfterMainMenuAwake(MainMenuController __instance)
    {
        if (!DVMPMod.Settings.ShowUniversalInMainMenu)
            return;

        if (MainMenuControllerPatch.MultiplayerButton == null)
            return;

        if (UniversalButton != null)
            return;

        GameObject template = MainMenuControllerPatch.MultiplayerButton;
        template.SetActive(false);
        UniversalButton = Object.Instantiate(template, template.transform.parent);
        template.SetActive(true);

        UniversalButton.name = "ButtonSelectable Universal";
        UniversalButton.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);

        var localize = UniversalButton.GetComponentInChildren<DV.Localization.Localize>();
        if (localize != null)
        {
            localize.key = Locale.MENU_UNIVERSAL_KEY;
            localize.UpdateLocalization();
        }

        Object.Destroy(UniversalButton.GetComponentInChildren<I2.Loc.Localize>());
        UniversalButton.ResetTooltip();
    }
}
