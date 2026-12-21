using System;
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
        [HarmonyPriority(Priority.High)]
        [HarmonyPatch(nameof(Repairable.StartRepairing))]
        public static bool StartRepairingPrefix(
            Repairable __instance,
            Character character,
            Repairable.FixActions action,
            ref bool __result)
        {
            if (__instance == null || action != Repairable.FixActions.Repair || !ServerSessionController.IsAuthoritative)
            {
                return true;
            }

            ServerSessionController? controller = PluginEntry.Instance?.ServerController;
            if (controller == null)
            {
                return true;
            }

            try
            {
                if (controller.TryInterceptRepairStart(character, __instance.Item, __instance, out bool blockVanilla))
                {
                    __result = !blockVanilla;
                    return false;
                }
            }
            catch (Exception ex)
            {
                ModLog.Error("Error in Repairable.StartRepairing prefix; falling back to vanilla repair", ex);
                return true;
            }

            return true;
        }

#if SERVER
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Repairable.ServerEventRead))]
        public static void ServerEventReadPostfix(Repairable __instance)
        {
            SessionManager? sessions = PluginEntry.Instance?.Sessions;
            if (__instance == null || sessions == null || sessions.ActiveCount == 0)
            {
                return;
            }

            Item? item = __instance.Item;
            if (item != null && sessions.IsItemLocked(item.ID) && __instance.CurrentFixer != null)
            {
                __instance.StopRepairing(__instance.CurrentFixer);
            }
        }
#endif

        [HarmonyPrefix]
        [HarmonyPatch(nameof(Repairable.Update))]
        public static bool UpdatePrefix(Repairable __instance)
        {
            SessionManager? sessions = PluginEntry.Instance?.Sessions;
            if (__instance == null || sessions == null || sessions.ActiveCount == 0)
            {
                return true;
            }

            Item? item = __instance.Item;
            if (item != null && sessions.IsItemLocked(item.ID))
            {
                // Espelha o comportamento vanilla durante reparo ativo (pausa deterioração/progresso vanilla enquanto o minigame está aberto).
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
            if (sessions != null && sessions.ActiveCount > 0 && sessions.IsItemLocked(target.ID))
            {
                // Espelha o vanilla: se um jogador está reparando o item, o bot escolhe outro alvo.
                __result = true;
            }
        }
    }
}