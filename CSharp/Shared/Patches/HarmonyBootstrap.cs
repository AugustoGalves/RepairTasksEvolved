using System;
using Barotrauma;
using HarmonyLib;

namespace RepairTasksEvolved.Patches
{
    public sealed class HarmonyBootstrap
    {
        public const string HarmonyId = "com.repairtasksevolved.mod";
        private Harmony? _harmony;

        public void ApplyAll()
        {
            try
            {
                _harmony = new Harmony(HarmonyId);
                _harmony.PatchAll(typeof(HarmonyBootstrap).Assembly);
            }
            catch (Exception ex)
            {
                DebugConsole.ThrowError($"[RepairTasksEvolved] Harmony patching error: {ex}");
            }
        }

        public void UnpatchAll()
        {
            try
            {
                _harmony?.UnpatchSelf();
                _harmony = null;
            }
            catch (Exception ex)
            {
                DebugConsole.ThrowError($"[RepairTasksEvolved] Harmony unpatch error: {ex}");
            }
        }
    }
}