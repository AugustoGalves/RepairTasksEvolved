using System;
using System.Collections.Generic;
using System.Globalization;
using Barotrauma;
using Microsoft.Xna.Framework;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Server;

namespace RepairTasksEvolved.Config
{
    public sealed class ModConsoleCommands
    {
        private List<DebugConsole.Command>? _registered;

        public void Register()
        {
            try
            {
                if (DebugConsole.Commands == null) return;
                _registered ??= new List<DebugConsole.Command>(4);
                if (_registered.Count > 0) return;

                AddCommand("rte_policy", "rte_policy [AllowVanilla|BlockRepair|KickClient]: Sets how unmodded players are handled.", args =>
                {
                    if (!CanConfigure()) return;
                    if (args.Length == 0 || !Enum.TryParse(args[0], true, out UnmoddedClientPolicy policy))
                    {
                        DebugConsole.NewMessage($"Current UnmoddedPolicy: {ModSettings.Current.UnmoddedPolicy}. Valid values: AllowVanilla, BlockRepair, KickClient.", Color.Yellow);
                        return;
                    }

                    ModSettings.Current.UnmoddedPolicy = policy;
                    SaveAndSync();
                    DebugConsole.NewMessage($"{ModConstants.LogPrefix} UnmoddedPolicy set to {policy}.", Color.LightGreen);
                });

                AddCommand("rte_bypass", "rte_bypass [true|false]: Toggles high-skill quick vanilla repair bypass.", args =>
                {
                    if (!CanConfigure()) return;
                    if (args.Length == 0 || !bool.TryParse(args[0], out bool enabled))
                    {
                        DebugConsole.NewMessage($"Current EnableHighSkillBypass: {ModSettings.Current.EnableHighSkillBypass}.", Color.Yellow);
                        return;
                    }

                    ModSettings.Current.EnableHighSkillBypass = enabled;
                    SaveAndSync();
                    DebugConsole.NewMessage($"{ModConstants.LogPrefix} EnableHighSkillBypass set to {enabled}.", Color.LightGreen);
                });

                AddCommand("rte_motion", "rte_motion [0.0 - 2.0]: Sets submarine motion perturbation multiplier.", args =>
                {
                    if (!CanConfigure()) return;
                    if (args.Length == 0 ||
                        !float.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float mult) ||
                        !float.IsFinite(mult))
                    {
                        DebugConsole.NewMessage(
                            $"Current SubmarineMotionMultiplier: {ModSettings.Current.SubmarineMotionMultiplier:F2}. Valid range: {ModSettings.MinSubmarineMotionMultiplier:F1} - {ModSettings.MaxSubmarineMotionMultiplier:F1}.",
                            Color.Yellow);
                        return;
                    }

                    ModSettings.Current.SubmarineMotionMultiplier = Math.Clamp(
                        mult,
                        ModSettings.MinSubmarineMotionMultiplier,
                        ModSettings.MaxSubmarineMotionMultiplier);
                    SaveAndSync();
                    DebugConsole.NewMessage(
                        $"{ModConstants.LogPrefix} SubmarineMotionMultiplier set to {ModSettings.Current.SubmarineMotionMultiplier:F2}.",
                        Color.LightGreen);
                });

                AddCommand("rte_shock", "rte_shock [true|false]: Toggles real electrical shock on energized repair failure.", args =>
                {
                    if (!CanConfigure()) return;
                    if (args.Length == 0 || !bool.TryParse(args[0], out bool shock))
                    {
                        DebugConsole.NewMessage($"Current EnableElectricalShockOnFailure: {ModSettings.Current.EnableElectricalShockOnFailure}.", Color.Yellow);
                        return;
                    }

                    ModSettings.Current.EnableElectricalShockOnFailure = shock;
                    SaveAndSync();
                    DebugConsole.NewMessage($"{ModConstants.LogPrefix} EnableElectricalShockOnFailure set to {shock}.", Color.LightGreen);
                });
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Failed to register console commands (non-fatal): {ex.Message}");
            }
        }

        public void Unregister()
        {
            if (_registered == null || _registered.Count == 0) return;

            try
            {
                if (DebugConsole.Commands != null)
                {
                    for (int i = 0; i < _registered.Count; i++)
                    {
                        DebugConsole.Commands.Remove(_registered[i]);
                    }
                }
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Failed to unregister console commands: {ex.Message}");
            }
            finally
            {
                _registered.Clear();
            }
        }

        private void AddCommand(string name, string help, Action<string[]> callback)
        {
            var cmd = new DebugConsole.Command(name, help, callback);
            DebugConsole.Commands.Add(cmd);
            _registered?.Add(cmd);
        }

        private static bool CanConfigure()
        {
            if (!ServerSessionController.IsAuthoritative)
            {
                DebugConsole.NewMessage($"{ModConstants.LogPrefix} Only the host or server can change mod settings.", Color.OrangeRed);
                return false;
            }
            return true;
        }

        private static void SaveAndSync()
        {
            ModSettings.Save();
#if SERVER
            PluginEntry.Instance?.Network.SendSyncSettings();
#endif
        }
    }
}
