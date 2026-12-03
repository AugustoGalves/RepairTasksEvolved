using System;
using System.Collections.Generic;
using System.Linq;
using Barotrauma;

namespace RepairTasksEvolved.Minigames
{
    public static class MinigameCatalog
    {
        private static readonly Dictionary<MinigameId, MinigameDescriptor> ById =
            new Dictionary<MinigameId, MinigameDescriptor>();

        private static readonly Dictionary<EquipmentCategory, List<MinigameDescriptor>> ByCategory =
            new Dictionary<EquipmentCategory, List<MinigameDescriptor>>();

        static MinigameCatalog()
        {
            // 5.1 Status Monitor
            Register(new MinigameDescriptor(MinigameId.Monitor_CalibrateSensors, EquipmentCategory.StatusMonitor, "rte.mg.monitor_calibrate", "electrical", 1.1f, 1.0f, 0.75f, 260, 226));
            Register(new MinigameDescriptor(MinigameId.Monitor_ReconnectCables, EquipmentCategory.StatusMonitor, "rte.mg.monitor_cables", "electrical", 1.0f, 0.9f, 0.55f, 264, 232));

            // 5.2 Navigation Terminal
            Register(new MinigameDescriptor(MinigameId.Nav_CalibrateGyroscope, EquipmentCategory.NavigationTerminal, "rte.mg.nav_gyroscope", "electrical", 1.1f, 1.1f, 0.85f, 264, 230));
            Register(new MinigameDescriptor(MinigameId.Nav_AlignCoordinates, EquipmentCategory.NavigationTerminal, "rte.mg.nav_coordinates", "electrical", 1.0f, 1.0f, 0.65f, 264, 236));
            Register(new MinigameDescriptor(MinigameId.Nav_ReconnectComponents, EquipmentCategory.NavigationTerminal, "rte.mg.nav_components", "electrical", 1.0f, 1.2f, 0.90f, 268, 234));

            // 5.3 Power Distributor / Junction Box
            Register(new MinigameDescriptor(MinigameId.Dist_ReconnectWires, EquipmentCategory.PowerDistributor, "rte.mg.dist_wires", "electrical", 1.1f, 0.9f, 0.65f, 260, 224));
            Register(new MinigameDescriptor(MinigameId.Dist_TightenTerminals, EquipmentCategory.PowerDistributor, "rte.mg.dist_terminals", "electrical", 1.1f, 1.1f, 0.75f, 264, 232));
            Register(new MinigameDescriptor(MinigameId.Dist_ReplaceFuses, EquipmentCategory.PowerDistributor, "rte.mg.dist_fuses", "electrical", 1.0f, 1.0f, 0.45f, 264, 228));

            // 5.4 Engine
            Register(new MinigameDescriptor(MinigameId.Engine_AlignShaftAndRotor, EquipmentCategory.Engine, "rte.mg.engine_shaft", "mechanical", 1.1f, 1.2f, 0.90f, 272, 236));
            Register(new MinigameDescriptor(MinigameId.Engine_ReplaceBearings, EquipmentCategory.Engine, "rte.mg.engine_bearings", "mechanical", 1.0f, 1.3f, 0.80f, 268, 234));
            Register(new MinigameDescriptor(MinigameId.Engine_LubricateComponents, EquipmentCategory.Engine, "rte.mg.engine_lubricate", "mechanical", 1.0f, 1.1f, 0.55f, 264, 228));

            // 5.5 Small Pump
            Register(new MinigameDescriptor(MinigameId.SmallPump_PipeGrid3x3, EquipmentCategory.SmallPump, "rte.mg.spump_grid", "mechanical", 1.1f, 0.9f, 0.50f, 256, 232));
            Register(new MinigameDescriptor(MinigameId.SmallPump_UnclogImpeller, EquipmentCategory.SmallPump, "rte.mg.spump_impeller", "mechanical", 1.1f, 1.1f, 0.75f, 264, 232));
            Register(new MinigameDescriptor(MinigameId.SmallPump_CleanFilter, EquipmentCategory.SmallPump, "rte.mg.spump_filter", "mechanical", 1.0f, 1.1f, 0.55f, 260, 226));
            Register(new MinigameDescriptor(MinigameId.SmallPump_ReplaceMechanicalSeal, EquipmentCategory.SmallPump, "rte.mg.spump_seal", "mechanical", 1.0f, 1.2f, 0.85f, 268, 236));

            // 5.6 Ballast / Large Pumps A & B
            Register(new MinigameDescriptor(MinigameId.LargePump_PipeGrid4x4, EquipmentCategory.LargePump, "rte.mg.lpump_grid", "mechanical", 1.1f, 1.1f, 0.55f, 272, 240));
            Register(new MinigameDescriptor(MinigameId.LargePump_BalancePressures, EquipmentCategory.LargePump, "rte.mg.lpump_pressure", "mechanical", 1.1f, 1.2f, 0.80f, 268, 234));
            Register(new MinigameDescriptor(MinigameId.LargePump_RebuildActuator, EquipmentCategory.LargePump, "rte.mg.lpump_actuator", "mechanical", 1.0f, 1.2f, 0.75f, 268, 234));

            // 5.7 Batteries
            Register(new MinigameDescriptor(MinigameId.Battery_BalanceCells, EquipmentCategory.Battery, "rte.mg.bat_cells", "electrical", 1.1f, 1.2f, 0.60f, 268, 234));
            Register(new MinigameDescriptor(MinigameId.Battery_ReplaceBusLinks, EquipmentCategory.Battery, "rte.mg.bat_bus", "electrical", 1.0f, 1.1f, 0.75f, 264, 228));
            Register(new MinigameDescriptor(MinigameId.Battery_CalibrateCharger, EquipmentCategory.Battery, "rte.mg.bat_charger", "electrical", 1.0f, 1.1f, 0.65f, 268, 234));

            // 5.8 Oxygen Generator
            Register(new MinigameDescriptor(MinigameId.O2_CalibrateMix, EquipmentCategory.OxygenGenerator, "rte.mg.o2_mix", "mechanical", 1.1f, 1.1f, 0.65f, 264, 230));
            Register(new MinigameDescriptor(MinigameId.O2_CleanFilters, EquipmentCategory.OxygenGenerator, "rte.mg.o2_filters", "mechanical", 1.1f, 1.2f, 0.55f, 264, 230));
            Register(new MinigameDescriptor(MinigameId.O2_SealLeaks, EquipmentCategory.OxygenGenerator, "rte.mg.o2_seals", "mechanical", 1.0f, 1.2f, 0.85f, 268, 234));

            // 5.9 Nuclear Reactor
            Register(new MinigameDescriptor(MinigameId.Reactor_StabilizeCoolant, EquipmentCategory.NuclearReactor, "rte.mg.rx_coolant", "electrical", 1.1f, 1.2f, 0.75f, 272, 238));
            Register(new MinigameDescriptor(MinigameId.Reactor_CalibrateRods, EquipmentCategory.NuclearReactor, "rte.mg.rx_rods", "electrical", 1.1f, 1.1f, 0.85f, 268, 234));
            Register(new MinigameDescriptor(MinigameId.Reactor_SyncTurbine, EquipmentCategory.NuclearReactor, "rte.mg.rx_turbine", "electrical", 1.0f, 1.1f, 0.90f, 272, 238));
            Register(new MinigameDescriptor(MinigameId.Reactor_BalanceOutput, EquipmentCategory.NuclearReactor, "rte.mg.rx_output", "electrical", 1.0f, 1.1f, 0.70f, 268, 234));
        }

        private static void Register(MinigameDescriptor descriptor)
        {
            ById[descriptor.Id] = descriptor;
            if (!ByCategory.TryGetValue(descriptor.Category, out var list))
            {
                list = new List<MinigameDescriptor>();
                ByCategory[descriptor.Category] = list;
            }
            list.Add(descriptor);
        }

        public static bool TryGet(MinigameId id, out MinigameDescriptor descriptor)
            => ById.TryGetValue(id, out descriptor!);

        public static IReadOnlyList<MinigameDescriptor> GetForCategory(EquipmentCategory category)
            => ByCategory.TryGetValue(category, out var list) ? list : Array.Empty<MinigameDescriptor>();

        public static MinigameDescriptor SelectWeightedMinigame(Item item, EquipmentCategory category, Random rng)
        {
            IReadOnlyList<MinigameDescriptor> candidates = GetForCategory(category);
            if (candidates.Count == 0)
            {
                throw new InvalidOperationException($"No minigames registered for category {category}.");
            }

            float conditionFraction = item.MaxCondition > 0f
                ? Math.Clamp(item.Condition / item.MaxCondition, 0f, 1f)
                : 0f;

            float[] weights = new float[candidates.Count];
            float totalWeight = 0f;

            for (int i = 0; i < candidates.Count; i++)
            {
                MinigameDescriptor candidate = candidates[i];
                float w = candidate.BaseWeight;

                if (conditionFraction < 0.25f)
                {
                    bool isStructural =
                        candidate.Id == MinigameId.Engine_ReplaceBearings ||
                        candidate.Id == MinigameId.SmallPump_UnclogImpeller ||
                        candidate.Id == MinigameId.SmallPump_ReplaceMechanicalSeal ||
                        candidate.Id == MinigameId.LargePump_RebuildActuator ||
                        candidate.Id == MinigameId.Battery_ReplaceBusLinks ||
                        candidate.Id == MinigameId.O2_SealLeaks ||
                        candidate.Id == MinigameId.Reactor_StabilizeCoolant ||
                        candidate.Id == MinigameId.Dist_ReplaceFuses;

                    if (isStructural)
                    {
                        w *= 1.45f;
                    }
                }
                else
                {
                    bool isCalibration =
                        candidate.Id == MinigameId.Monitor_CalibrateSensors ||
                        candidate.Id == MinigameId.Nav_CalibrateGyroscope ||
                        candidate.Id == MinigameId.Dist_TightenTerminals ||
                        candidate.Id == MinigameId.Engine_AlignShaftAndRotor ||
                        candidate.Id == MinigameId.LargePump_BalancePressures ||
                        candidate.Id == MinigameId.Battery_CalibrateCharger ||
                        candidate.Id == MinigameId.O2_CalibrateMix ||
                        candidate.Id == MinigameId.Reactor_CalibrateRods ||
                        candidate.Id == MinigameId.Reactor_BalanceOutput;

                    if (isCalibration)
                    {
                        w *= 1.35f;
                    }
                }

                weights[i] = w;
                totalWeight += w;
            }

            double roll = rng.NextDouble() * totalWeight;
            float cumulative = 0f;
            for (int i = 0; i < candidates.Count; i++)
            {
                cumulative += weights[i];
                if (roll <= cumulative)
                {
                    return candidates[i];
                }
            }

            return candidates.Last();
        }
    }
}