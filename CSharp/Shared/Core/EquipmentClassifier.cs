using System;
using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Items.Components;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Core
{
    public static class EquipmentClassifier
    {
        private const float LargePumpMaxFlowThreshold = 120f;

        private static readonly string[] ReactorTokens = { "reactor" };
        private static readonly string[] NavTerminalTokens = { "navterminal", "navigationterminal", "commandterminal" };
        private static readonly string[] StatusMonitorTokens = { "statusmonitor", "sonar_monitor", "sonarmonitor" };
        private static readonly string[] EngineTokens = { "engine", "shuttleengine" };
        private static readonly string[] OxygenGeneratorTokens = { "oxygengenerator", "o2generator" };
        private static readonly string[] BatteryTokens = { "battery", "supercapacitor" };
        private static readonly string[] PumpTokens = { "pump", "ballast" };
        private static readonly string[] LargePumpTokens = { "largepump", "ballastpump", "ballast" };
        private static readonly string[] PowerDistributorTokens = { "junctionbox", "powerdistributor", "relaycomponent", "chargingdock" };
        private static readonly string[] DoorTokens = { "door", "hatch", "ductblock" };

        public static EquipmentCategory Classify(Item? item)
        {
            if (item == null || item.Removed || item.Prefab == null || item.GetComponent<Repairable>() == null)
            {
                return EquipmentCategory.Unsupported;
            }

            string id = item.Prefab.Identifier.Value ?? string.Empty;
            IEnumerable<Identifier>? tags = null;

            bool Matches(string[] tokens)
            {
                if (ContainsAnyToken(id, tokens)) return true;

                tags ??= item.GetTags();
                return TagsContainAnyToken(tags, tokens);
            }

            // 1. Nuclear Reactor
            if (item.GetComponent<Reactor>() != null || Matches(ReactorTokens))
            {
                return EquipmentCategory.NuclearReactor;
            }

            // 2. Navigation Terminal / Steering (checado antes de StatusHUD pois terminais de navegação podem conter sonar)
            if (item.GetComponent<Steering>() != null || Matches(NavTerminalTokens))
            {
                return EquipmentCategory.NavigationTerminal;
            }

            // 3. Status Monitor
            if (item.GetComponent<StatusHUD>() != null || Matches(StatusMonitorTokens))
            {
                return EquipmentCategory.StatusMonitor;
            }

            // 4. Engine
            if (item.GetComponent<Engine>() != null || Matches(EngineTokens)) return EquipmentCategory.Engine;

            // 5. Oxygen Generator
            if (item.GetComponent<OxygenGenerator>() != null || Matches(OxygenGeneratorTokens))
            {
                return EquipmentCategory.OxygenGenerator;
            }

            // 6. Battery Array
            if (item.GetComponent<PowerContainer>() != null || Matches(BatteryTokens))
            {
                return EquipmentCategory.Battery;
            }

            // 7. Pumps (Large / Ballast vs Small Bilge Pump)
            Pump? pump = item.GetComponent<Pump>();
            if (pump != null || Matches(PumpTokens))
            {
                bool isLargeOrBallast =
                    Matches(LargePumpTokens) ||
                    (pump != null && float.IsFinite(pump.MaxFlow) && Math.Abs(pump.MaxFlow) >= LargePumpMaxFlowThreshold);

                return isLargeOrBallast
                    ? EquipmentCategory.LargePump
                    : EquipmentCategory.SmallPump;
            }

            // 8. Power Distributor / Junction Box / Relay
            if (item.GetComponent<PowerTransfer>() != null || Matches(PowerDistributorTokens))
            {
                return EquipmentCategory.PowerDistributor;
            }

            // 9. Doors & Hatches (todas as portas, escotilhas, escotilhas com botões e dutos reparáveis)
            if (item.GetComponent<Door>() != null || Matches(DoorTokens))
            {
                return EquipmentCategory.Door;
            }

            return EquipmentCategory.Unsupported;
        }

        private static bool ContainsAnyToken(string source, string[] tokens)
        {
            if (string.IsNullOrEmpty(source)) return false;

            for (int i = 0; i < tokens.Length; i++)
            {
                if (source.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }

            return false;
        }

        private static bool TagsContainAnyToken(IEnumerable<Identifier>? tags, string[] tokens)
        {
            if (tags == null) return false;

            foreach (Identifier tag in tags)
            {
                string tagValue = tag.Value;
                if (ContainsAnyToken(tagValue, tokens)) return true;
            }

            return false;
        }
    }
}
