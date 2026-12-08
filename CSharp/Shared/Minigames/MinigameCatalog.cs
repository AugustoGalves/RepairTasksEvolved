using System;
using System.Collections.Generic;
using System.Linq;
using Barotrauma;

namespace RepairTasksEvolved.Minigames
{
    public enum EquipmentCategory : byte
    {
        Unsupported = 0,
        StatusMonitor = 1,
        NavigationTerminal = 2,
        PowerDistributor = 3,
        Engine = 4,
        SmallPump = 5,
        LargePump = 6,
        Battery = 7,
        OxygenGenerator = 8,
        NuclearReactor = 9
    }

    public enum MinigameId : ushort
    {
        None = 0,

        // Status Monitor (2)
        Monitor_CalibrateSensors = 1,
        Monitor_ReconnectCables = 2,

        // Navigation Terminal (3)
        Nav_CalibrateGyroscope = 3,
        Nav_AlignCoordinates = 4,
        Nav_ReconnectComponents = 5,

        // Power Distributor / Junction Box (2)
        Dist_ReconnectWires = 6,
        Dist_TightenTerminals = 7,

        // Engine (1)
        Engine_ShaftSkillCheck = 9,

        // Small Pump (1)
        SmallPump_PipeGrid5x5 = 12,

        // Ballast / Large Pumps (2)
        LargePump_PipeGrid5x5 = 16,
        LargePump_CleanFilter = 17,

        // Batteries (1)
        Battery_BalanceCells = 19,

        // Oxygen Generator (2)
        O2_CalibrateMix = 22,
        O2_SealLeaks = 24,

        // Nuclear Reactor (2)
        Reactor_Minesweeper = 25,
        Reactor_PipeGrid7x7 = 26
    }

    /// <summary>
    /// Metadados de configuração, peso de sorteio e dimensões visuais de um minigame.
    /// </summary>
    public sealed class MinigameDescriptor
    {
        public MinigameId Id { get; }
        public EquipmentCategory Category { get; }
        public string TitleLocalizationKey { get; }
        public string PrimarySkillIdentifier { get; }
        public float BaseWeight { get; }
        public float MinCompletionSeconds { get; }
        public float MotionSensitivity { get; }
        public int OverlayWidth { get; }
        public int OverlayHeight { get; }

        public MinigameDescriptor(
            MinigameId id,
            EquipmentCategory category,
            string titleLocalizationKey,
            string primarySkillIdentifier,
            float baseWeight = 1.0f,
            float minCompletionSeconds = 1.0f,
            float motionSensitivity = 0.7f,
            int overlayWidth = 260,
            int overlayHeight = 230)
        {
            Id = id;
            Category = category;
            TitleLocalizationKey = titleLocalizationKey;
            PrimarySkillIdentifier = primarySkillIdentifier;
            BaseWeight = baseWeight;
            MinCompletionSeconds = minCompletionSeconds;
            MotionSensitivity = motionSensitivity;
            OverlayWidth = overlayWidth;
            OverlayHeight = overlayHeight;
        }
    }

    /// <summary>
    /// Catálogo central de minigames disponíveis por categoria de equipamento.
    /// </summary>
    public static class MinigameCatalog
    {
        private static readonly Dictionary<MinigameId, MinigameDescriptor> ById =
            new Dictionary<MinigameId, MinigameDescriptor>();

        private static readonly Dictionary<EquipmentCategory, List<MinigameDescriptor>> ByCategory =
            new Dictionary<EquipmentCategory, List<MinigameDescriptor>>();

        static MinigameCatalog()
        {
            // Status Monitor (2)
            Register(new MinigameDescriptor(MinigameId.Monitor_CalibrateSensors, EquipmentCategory.StatusMonitor, "rte.mg.monitor_calibrate", "electrical", 1.1f, 1.0f, 0.75f, 260, 226));
            Register(new MinigameDescriptor(MinigameId.Monitor_ReconnectCables, EquipmentCategory.StatusMonitor, "rte.mg.monitor_cables", "electrical", 1.0f, 0.9f, 0.55f, 264, 232));

            // Navigation Terminal (3)
            Register(new MinigameDescriptor(MinigameId.Nav_CalibrateGyroscope, EquipmentCategory.NavigationTerminal, "rte.mg.nav_gyroscope", "helm", 1.1f, 1.0f, 0.80f, 264, 232));
            Register(new MinigameDescriptor(MinigameId.Nav_AlignCoordinates, EquipmentCategory.NavigationTerminal, "rte.mg.nav_coordinates", "helm", 1.0f, 1.1f, 0.65f, 268, 236));
            Register(new MinigameDescriptor(MinigameId.Nav_ReconnectComponents, EquipmentCategory.NavigationTerminal, "rte.mg.nav_components", "electrical", 1.0f, 1.2f, 0.75f, 268, 236));

            // Power Distributor / Junction Box (2)
            Register(new MinigameDescriptor(MinigameId.Dist_ReconnectWires, EquipmentCategory.PowerDistributor, "rte.mg.dist_wires", "electrical", 1.1f, 0.9f, 0.65f, 260, 224));
            Register(new MinigameDescriptor(MinigameId.Dist_TightenTerminals, EquipmentCategory.PowerDistributor, "rte.mg.dist_terminals", "electrical", 1.1f, 1.1f, 0.75f, 264, 232));

            // Engine (1)
            Register(new MinigameDescriptor(MinigameId.Engine_ShaftSkillCheck, EquipmentCategory.Engine, "rte.mg.engine_shaft_check", "mechanical", 1.0f, 1.5f, 0.75f, 268, 244));

            // Small Pump (1)
            Register(new MinigameDescriptor(MinigameId.SmallPump_PipeGrid5x5, EquipmentCategory.SmallPump, "rte.mg.spump_grid", "mechanical", 1.0f, 0.9f, 0.50f, 264, 236));

            // Ballast / Large Pumps (2)
            Register(new MinigameDescriptor(MinigameId.LargePump_PipeGrid5x5, EquipmentCategory.LargePump, "rte.mg.lpump_grid", "mechanical", 1.1f, 1.1f, 0.55f, 272, 240));
            Register(new MinigameDescriptor(MinigameId.LargePump_CleanFilter, EquipmentCategory.LargePump, "rte.mg.lpump_filter", "mechanical", 1.0f, 1.2f, 0.55f, 272, 240));

            // Batteries (1)
            Register(new MinigameDescriptor(MinigameId.Battery_BalanceCells, EquipmentCategory.Battery, "rte.mg.bat_cells", "electrical", 1.0f, 1.2f, 0.60f, 268, 234));

            // Oxygen Generator (2)
            Register(new MinigameDescriptor(MinigameId.O2_CalibrateMix, EquipmentCategory.OxygenGenerator, "rte.mg.o2_mix", "mechanical", 1.1f, 1.1f, 0.65f, 264, 230));
            Register(new MinigameDescriptor(MinigameId.O2_SealLeaks, EquipmentCategory.OxygenGenerator, "rte.mg.o2_seals", "mechanical", 1.0f, 1.2f, 0.85f, 268, 234));

            // Nuclear Reactor (2)
            Register(new MinigameDescriptor(MinigameId.Reactor_Minesweeper, EquipmentCategory.NuclearReactor, "rte.mg.rx_minesweeper", "electrical", 1.0f, 1.2f, 0.45f, 286, 262));
            Register(new MinigameDescriptor(MinigameId.Reactor_PipeGrid7x7, EquipmentCategory.NuclearReactor, "rte.mg.rx_pipe", "electrical", 1.1f, 1.2f, 0.50f, 292, 258));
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

            float conditionFraction = (item != null && item.MaxCondition > 0f)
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
                        candidate.Id == MinigameId.Nav_ReconnectComponents ||
                        candidate.Id == MinigameId.O2_SealLeaks ||
                        candidate.Id == MinigameId.Reactor_PipeGrid7x7;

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
                        candidate.Id == MinigameId.Engine_ShaftSkillCheck ||
                        candidate.Id == MinigameId.O2_CalibrateMix ||
                        candidate.Id == MinigameId.Reactor_Minesweeper;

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