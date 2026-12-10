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
        // Note: Do not suppress ServerEventRead before msg is consumed by Barotrauma.
        // ServerEventRead reads FixActions from IReadMessage and delegates to StartRepairing,
        // which is intercepted by StartRepairingPrefix above. As a defensive guard, ensure
        // CurrentFixer does not remain bound if the item is locked by an active minigame session.
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Repairable.ServerEventRead))]
        public static void ServerEventReadPostfix(Repairable __instance)
        {
            Item? item = __instance.Item;
            SessionManager? sessions = PluginEntry.Instance?.Sessions;
            if (item != null && sessions != null && sessions.IsItemLocked(item.ID))
            {
                if (__instance.CurrentFixer != null)
                {
                    __instance.CurrentFixer = null;
                }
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
                // Release any residual vanilla fixer (e.g., a bot that was repairing before a player took over)
                // so the bot does not stay stuck on a frozen Repairable component.
                if (__instance.CurrentFixer != null)
                {
                    __instance.CurrentFixer = null;
                }
                return false;
            }

            return true;
        }
    }
}