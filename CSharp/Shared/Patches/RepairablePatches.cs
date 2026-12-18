using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Server;

namespace RepairTasksEvolved.Patches
{
    [HarmonyPatch(typeof(Repairable))]
    public static class RepairablePatches
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Repairable.StartRepairing))]
        public static bool StartRepairingPrefix(
            Repairable __instance,
            Character character,
            Repairable.FixActions action,
            ref bool __result)
        {
            if (action != Repairable.FixActions.Repair || !ServerSessionController.IsAuthoritative)
            {
                return true;
            }

            ServerSessionController? controller = PluginEntry.Instance?.ServerController;
            if (controller == null)
            {
                return true;
            }

            if (controller.TryInterceptRepairStart(character, __instance.Item, __instance, out bool blockVanilla))
            {
                __result = !blockVanilla;
                return false;
            }

            return true;
        }

#if SERVER
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Repairable.ServerEventRead))]
        public static void ServerEventReadPostfix(Repairable __instance)
        {
            Item? item = __instance.Item;
            SessionManager? sessions = PluginEntry.Instance?.Sessions;
            if (item != null && sessions != null && sessions.IsItemLocked(item.ID) && __instance.CurrentFixer != null)
            {
                __instance.StopRepairing(__instance.CurrentFixer);
            }
        }
#endif

        [HarmonyPrefix]
        [HarmonyPatch(nameof(Repairable.Update))]
        public static bool UpdatePrefix(Repairable __instance)
        {
            Item? item = __instance.Item;
            SessionManager? sessions = PluginEntry.Instance?.Sessions;
            if (item == null || sessions == null)
            {
                return true;
            }

            if (sessions.IsItemLocked(item.ID))
            {
                if (__instance.CurrentFixer != null)
                {
                    __instance.StopRepairing(__instance.CurrentFixer);
                }
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(AIObjectiveRepairItems), nameof(AIObjectiveRepairItems.IsItemRepairedByAnother))]
    public static class AIObjectiveRepairItemsPatches
    {
        [HarmonyPostfix]
        public static void IsItemRepairedByAnotherPostfix(Character character, Item target, ref bool __result)
        {
            if (__result || character == null || target == null || !character.IsBot)
            {
                return;
            }

            SessionManager? sessions = PluginEntry.Instance?.Sessions;
            if (sessions != null && sessions.IsItemLocked(target.ID))
            {
                // Espelha o vanilla: se um jogador está reparando o item, o bot escolhe outro alvo.
                __result = true;
            }
        }
    }
}