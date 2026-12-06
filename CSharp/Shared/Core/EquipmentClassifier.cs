using System;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Core
{
    public static class EquipmentClassifier
    {
        public static EquipmentCategory Classify(Item? item)
        {
            if (item == null || item.Removed || item.GetComponent<Repairable>() == null)
            {
                return EquipmentCategory.Unsupported;
            }

            string id = item.Prefab.Identifier.Value.ToLowerInvariant();
            string[] tags = item.GetTags().Select(t => t.Value.ToLowerInvariant()).ToArray();

            bool HasTagOrId(params string[] tokens)
            {
                foreach (string token in tokens)
                {
                    if (id.Contains(token, StringComparison.Ordinal) ||
                        tags.Any(t => t.Contains(token, StringComparison.Ordinal)))
                    {
                        return true;
                    }
                }
                return false;
            }

            // 1. Nuclear Reactor
            if (item.GetComponent<Reactor>() != null || HasTagOrId("reactor"))
            {
                return EquipmentCategory.NuclearReactor;
            }

            // 2. Navigation Terminal / Steering (sem minigames ativos: retorna Unsupported para manter reparo vanilla)
            if (item.GetComponent<Steering>() != null || HasTagOrId("navterminal", "navigationterminal", "commandterminal"))
            {
                return EquipmentCategory.Unsupported;
            }

            // 3. Status Monitor
            if (item.GetComponent<StatusHUD>() != null || HasTagOrId("statusmonitor", "sonar_monitor", "sonarmonitor"))
            {
                return EquipmentCategory.StatusMonitor;
            }

            // 4. Engine
            if (item.GetComponent<Engine>() != null || HasTagOrId("engine", "shuttleengine"))
            {
                return EquipmentCategory.Engine;
            }

            // 5. Oxygen Generator
            if (item.GetComponent<OxygenGenerator>() != null || HasTagOrId("oxygengenerator", "o2generator"))
            {
                return EquipmentCategory.OxygenGenerator;
            }

            // 6. Battery Array
            if (item.GetComponent<PowerContainer>() != null || HasTagOrId("battery", "supercapacitor"))
            {
                return EquipmentCategory.Battery;
            }

            // 7. Pumps (Large / Ballast vs Small Bilge Pump)
            Pump? pump = item.GetComponent<Pump>();
            if (pump != null || HasTagOrId("pump", "ballast"))
            {
                bool isLargeOrBallast =
                    HasTagOrId("largepump", "ballastpump", "ballast") ||
                    (pump != null && Math.Abs(pump.MaxFlow) >= 120f);

                return isLargeOrBallast
                    ? EquipmentCategory.LargePump
                    : EquipmentCategory.SmallPump;
            }

            // 8. Power Distributor / Junction Box / Relay
            if (item.GetComponent<PowerTransfer>() != null || HasTagOrId("junctionbox", "powerdistributor", "relaycomponent", "chargingdock"))
            {
                return EquipmentCategory.PowerDistributor;
            }

            return EquipmentCategory.Unsupported;
        }
    }
}