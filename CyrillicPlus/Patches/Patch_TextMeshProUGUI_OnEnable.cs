using HarmonyLib;
using TMPro;
using UnityEngine;

namespace CyrillicPlus.Patches
{
    [HarmonyPatch(typeof(TextMeshProUGUI), "OnEnable")]

    internal sealed class Patch_TextMeshProUGUI_OnEnable
    {
        public static void Postfix(TextMeshProUGUI __instance)
        {
            CyrillicPlusBasePlugin.ProccessComponent(__instance);
        }
    }
}
