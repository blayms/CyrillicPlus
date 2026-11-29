using HarmonyLib;
using TMPro;

namespace CyrillicPlus.Patches
{
    [HarmonyPatch(typeof(TextMeshPro), "OnEnable")]

    internal sealed class Patch_TextMeshPro_OnEnable
    {
        public static void Postfix(TextMeshPro __instance)
        {
            CyrillicPlusBasePlugin.ProccessComponent(__instance);
        }
    }
}
