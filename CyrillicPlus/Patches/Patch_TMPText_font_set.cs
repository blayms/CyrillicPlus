using HarmonyLib;
using TMPro;

namespace CyrillicPlus.Patches
{
    [HarmonyPatch(typeof(TMP_Text), "font", MethodType.Setter)]

    internal sealed class Patch_TMPText_font_set
    {
        public static void Postfix(TMP_Text __instance)
        {
            CyrillicPlusBasePlugin.ProccessComponent(__instance);
        }
    }
}
