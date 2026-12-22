using System;
using System.Collections.Generic;
using Barotrauma;
using RepairTasksEvolved.Config;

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
        NuclearReactor = 9,
        Door = 10,
        SecureCabinet = 11,
        TurretLoader = 12,
        Turret = 13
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

        // Engine (2)
        Engine_ShaftSkillCheck = 9,
        Engine_RefillOil = 28,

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
        Reactor_PipeGrid7x7 = 26,

        // Doors & Hatches (1)
        Door_WeldBreaches = 27,

        // Secure & Toxin Cabinets (1)
        Cabinet_Lockpick = 29,

        // Turret Ammo Loaders (2)
        Loader_AlignFeeder = 30,
        Loader_CalibrateTiming = 31,

        // Exterior Turrets (1)
        Turret_InstallGears = 32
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
        private const float CriticalConditionThreshold = ModBalanceConfig.SelectionWeights.CriticalConditionThreshold;
        private const float StructuralDamageWeightMultiplier = ModBalanceConfig.SelectionWeights.StructuralDamageWeightMultiplier;
        private const float CalibrationWeightMultiplier = ModBalanceConfig.SelectionWeights.CalibrationWeightMultiplier;

        private static readonly Dictionary<MinigameId, MinigameDescriptor> ById =
            new Dictionary<MinigameId, MinigameDescriptor>();

        private static readonly Dictionary<EquipmentCategory, IReadOnlyList<MinigameDescriptor>> ByCategory =
            new Dictionary<EquipmentCategory, IReadOnlyList<MinigameDescriptor>>();

        private static readonly List<MinigameDescriptor> AllList = new List<MinigameDescriptor>();

        public static IReadOnlyList<MinigameDescriptor> AllDescriptors => AllList;

        static MinigameCatalog()
        {
            var builders = new Dictionary<EquipmentCategory, List<MinigameDescriptor>>();

            void Register(MinigameDescriptor descriptor)
            {
                ById[descriptor.Id] = descriptor;
                AllList.Add(descriptor);
                if (!builders.TryGetValue(descriptor.Category, out List<MinigameDescriptor>? list))
                {
                    list = new List<MinigameDescriptor>();
                    builders[descriptor.Category] = list;
                }
                list.Add(descriptor);
            }

            // Tamanhos padronizados de janela: padrão único (286x258) para a maioria dos minigames,
            // além dos formatos Paisagem (WideW x WideH), Compacto (CompactH) e Retrato (PortraitW x PortraitH).
            const int StdW = 286;
            const int StdH = 258;
            const int CompactH = 224;
            const int WideW = 310;
            const int WideH = 220;
            const int PortraitW = 286;
            const int PortraitH = 304;

            // Status Monitor (2)
            Register(new MinigameDescriptor(MinigameId.Monitor_CalibrateSensors, EquipmentCategory.StatusMonitor, "rte.mg.monitor_calibrate", "electrical", 1.1f, 1.0f, 0.75f, StdW, CompactH));
            Register(new MinigameDescriptor(MinigameId.Monitor_ReconnectCables, EquipmentCategory.StatusMonitor, "rte.mg.monitor_cables", "electrical", 1.0f, 0.9f, 0.55f, StdW, StdH));

            // Navigation Terminal (3)
            Register(new MinigameDescriptor(MinigameId.Nav_CalibrateGyroscope, EquipmentCategory.NavigationTerminal, "rte.mg.nav_gyroscope", "helm", 1.1f, 1.0f, 0.80f, 320, 238));
            Register(new MinigameDescriptor(MinigameId.Nav_AlignCoordinates, EquipmentCategory.NavigationTerminal, "rte.mg.nav_coordinates", "helm", 1.0f, 1.1f, 0.65f, StdW, StdH));
            Register(new MinigameDescriptor(MinigameId.Nav_ReconnectComponents, EquipmentCategory.NavigationTerminal, "rte.mg.nav_components", "electrical", 1.0f, 1.2f, 0.75f, StdW, StdH));

            // Power Distributor / Junction Box (2)
            Register(new MinigameDescriptor(MinigameId.Dist_ReconnectWires, EquipmentCategory.PowerDistributor, "rte.mg.dist_wires", "electrical", 1.1f, 0.9f, 0.65f, StdW, StdH));
            Register(new MinigameDescriptor(MinigameId.Dist_TightenTerminals, EquipmentCategory.PowerDistributor, "rte.mg.dist_terminals", "electrical", 1.1f, 1.1f, 0.75f, StdW, StdH));

            // Engine (2)
            Register(new MinigameDescriptor(MinigameId.Engine_ShaftSkillCheck, EquipmentCategory.Engine, "rte.mg.engine_shaft_check", "mechanical", 1.0f, 1.5f, 0.75f, StdW, CompactH));
            Register(new MinigameDescriptor(MinigameId.Engine_RefillOil, EquipmentCategory.Engine, "rte.mg.engine_oil", "mechanical", 1.0f, 1.2f, 0.65f, StdW, StdH));

            // Small Pump (1)
            Register(new MinigameDescriptor(MinigameId.SmallPump_PipeGrid5x5, EquipmentCategory.SmallPump, "rte.mg.spump_grid", "mechanical", 1.0f, 0.9f, 0.50f, WideW, WideH));

            // Ballast / Large Pumps (2)
            Register(new MinigameDescriptor(MinigameId.LargePump_PipeGrid5x5, EquipmentCategory.LargePump, "rte.mg.lpump_grid", "mechanical", 1.1f, 1.1f, 0.55f, WideW, WideH));
            Register(new MinigameDescriptor(MinigameId.LargePump_CleanFilter, EquipmentCategory.LargePump, "rte.mg.lpump_filter", "mechanical", 1.0f, 1.2f, 0.55f, StdW, StdH));

            // Batteries (1)
            Register(new MinigameDescriptor(MinigameId.Battery_BalanceCells, EquipmentCategory.Battery, "rte.mg.bat_cells", "electrical", 1.0f, 1.2f, 0.60f, WideW, WideH));

            // Oxygen Generator (2)
            Register(new MinigameDescriptor(MinigameId.O2_CalibrateMix, EquipmentCategory.OxygenGenerator, "rte.mg.o2_mix", "mechanical", 1.1f, 1.1f, 0.65f, WideW, WideH));
            Register(new MinigameDescriptor(MinigameId.O2_SealLeaks, EquipmentCategory.OxygenGenerator, "rte.mg.o2_seals", "mechanical", 1.0f, 1.2f, 0.85f, StdW, StdH));

            // Nuclear Reactor (2)
            Register(new MinigameDescriptor(MinigameId.Reactor_Minesweeper, EquipmentCategory.NuclearReactor, "rte.mg.rx_minesweeper", "electrical", 1.0f, 1.2f, 0.45f, StdW, StdH));
            Register(new MinigameDescriptor(MinigameId.Reactor_PipeGrid7x7, EquipmentCategory.NuclearReactor, "rte.mg.rx_pipe", "electrical", 1.1f, 1.2f, 0.50f, StdW, StdH));

            // Doors & Hatches (1) — orientação Retrato (PortraitW x PortraitH) com chapa alta + mostrador térmico acoplado e console de solda embaixo
            Register(new MinigameDescriptor(MinigameId.Door_WeldBreaches, EquipmentCategory.Door, "rte.mg.door_weld", "mechanical", 1.1f, 1.2f, 0.65f, PortraitW, PortraitH));

            // Secure & Toxin Cabinets (1) — lockpicking mecânico em corte transversal (WideW x WideH)
            Register(new MinigameDescriptor(MinigameId.Cabinet_Lockpick, EquipmentCategory.SecureCabinet, "rte.mg.cab_lockpick", "mechanical", 1.0f, 1.3f, 0.55f, WideW, WideH));

            // Turret Ammo Loaders (2) — desobstrução/ciclo de culatra + calibragem de disparo
            Register(new MinigameDescriptor(MinigameId.Loader_AlignFeeder, EquipmentCategory.TurretLoader, "rte.mg.ldr_feed", "mechanical", 1.1f, 1.2f, 0.65f, WideW, WideH));
            Register(new MinigameDescriptor(MinigameId.Loader_CalibrateTiming, EquipmentCategory.TurretLoader, "rte.mg.ldr_cal", "mechanical", 1.0f, 1.1f, 0.55f, WideW, WideH));

            // Exterior Turrets (1) — montagem de trem de engrenagens internas (WideW x WideH)
            Register(new MinigameDescriptor(MinigameId.Turret_InstallGears, EquipmentCategory.Turret, "rte.mg.tur_gear", "mechanical", 1.0f, 1.3f, 0.55f, WideW, WideH));

            foreach (var pair in builders)
            {
                ByCategory[pair.Key] = pair.Value.AsReadOnly();
            }
        }

        public static bool TryGet(MinigameId id, out MinigameDescriptor descriptor)
            => ById.TryGetValue(id, out descriptor!);

        public static IReadOnlyList<MinigameDescriptor> GetForCategory(EquipmentCategory category)
            => ByCategory.TryGetValue(category, out IReadOnlyList<MinigameDescriptor>? list)
                ? list
                : Array.Empty<MinigameDescriptor>();

        public static bool TrySelectWeightedMinigame(
            Item? item,
            EquipmentCategory category,
            Random rng,
            MinigameId excludedId,
            out MinigameDescriptor? selected)
        {
            selected = null;
            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            IReadOnlyList<MinigameDescriptor> candidates = GetForCategory(category);
            if (candidates.Count == 0) return false;

            int enabledCount = 0;
            int singleEnabledIndex = -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (!ModSettings.Current.IsMinigameEnabled(candidates[i].Id)) continue;
                enabledCount++;
                singleEnabledIndex = i;
            }

            if (enabledCount == 0) return false;
            if (enabledCount == 1)
            {
                selected = candidates[singleEnabledIndex];
                return true;
            }

            bool excludeActive = excludedId != MinigameId.None;
            float conditionFraction = (item != null && float.IsFinite(item.MaxCondition) && item.MaxCondition > 0f && float.IsFinite(item.Condition))
                ? Math.Clamp(item.Condition / item.MaxCondition, 0f, 1f)
                : 0f;

            float totalWeight = 0f;
            int firstEligibleIndex = -1;
            int lastEligibleIndex = -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (!ModSettings.Current.IsMinigameEnabled(candidates[i].Id)) continue;
                if (excludeActive && candidates[i].Id == excludedId) continue;
                if (firstEligibleIndex < 0) firstEligibleIndex = i;
                lastEligibleIndex = i;
                totalWeight += ComputeSelectionWeight(candidates[i], conditionFraction);
            }

            if (firstEligibleIndex < 0)
            {
                excludeActive = false;
                totalWeight = 0f;
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (!ModSettings.Current.IsMinigameEnabled(candidates[i].Id)) continue;
                    if (firstEligibleIndex < 0) firstEligibleIndex = i;
                    lastEligibleIndex = i;
                    totalWeight += ComputeSelectionWeight(candidates[i], conditionFraction);
                }
            }

            if (firstEligibleIndex < 0) return false;
            if (totalWeight <= 0f)
            {
                selected = candidates[firstEligibleIndex];
                return true;
            }

            double roll = rng.NextDouble() * totalWeight;
            float cumulative = 0f;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (!ModSettings.Current.IsMinigameEnabled(candidates[i].Id)) continue;
                if (excludeActive && candidates[i].Id == excludedId) continue;
                cumulative += ComputeSelectionWeight(candidates[i], conditionFraction);
                if (roll <= cumulative)
                {
                    selected = candidates[i];
                    return true;
                }
            }

            selected = candidates[lastEligibleIndex];
            return true;
        }

        public static MinigameDescriptor SelectWeightedMinigame(
            Item? item,
            EquipmentCategory category,
            Random rng,
            MinigameId excludedId = MinigameId.None)
        {
            if (TrySelectWeightedMinigame(item, category, rng, excludedId, out MinigameDescriptor? selected) && selected != null)
            {
                return selected;
            }

            IReadOnlyList<MinigameDescriptor> candidates = GetForCategory(category);
            if (candidates.Count == 0)
            {
                throw new InvalidOperationException($"No minigames registered for category {category}.");
            }
            return candidates[0];
        }

        private static float ComputeSelectionWeight(MinigameDescriptor candidate, float conditionFraction)
        {
            float w = float.IsFinite(candidate.BaseWeight) && candidate.BaseWeight > 0f
                ? candidate.BaseWeight
                : 0f;

            if (conditionFraction < CriticalConditionThreshold)
            {
                if (candidate.Id == MinigameId.Nav_ReconnectComponents ||
                    candidate.Id == MinigameId.O2_SealLeaks ||
                    candidate.Id == MinigameId.Reactor_PipeGrid7x7 ||
                    candidate.Id == MinigameId.Door_WeldBreaches)
                {
                    w *= StructuralDamageWeightMultiplier;
                }
            }
            else
            {
                if (candidate.Id == MinigameId.Monitor_CalibrateSensors ||
                    candidate.Id == MinigameId.Nav_CalibrateGyroscope ||
                    candidate.Id == MinigameId.Dist_TightenTerminals ||
                    candidate.Id == MinigameId.Engine_ShaftSkillCheck ||
                    candidate.Id == MinigameId.O2_CalibrateMix ||
                    candidate.Id == MinigameId.Reactor_Minesweeper)
                {
                    w *= CalibrationWeightMultiplier;
                }
            }

            return w;
        }
    }
}
