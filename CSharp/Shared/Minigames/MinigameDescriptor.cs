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

        // 5.1 Status Monitor (2)
        Monitor_CalibrateSensors = 1,
        Monitor_ReconnectCables = 2,

        // 5.2 Navigation Terminal (3)
        Nav_CalibrateGyroscope = 3,
        Nav_AlignCoordinates = 4,
        Nav_ReconnectComponents = 5,

        // 5.3 Power Distributor / Junction Box (3)
        Dist_ReconnectWires = 6,
        Dist_TightenTerminals = 7,
        Dist_ReplaceFuses = 8,

        // 5.4 Engine (3)
        Engine_AlignShaftAndRotor = 9,
        Engine_ReplaceBearings = 10,
        Engine_LubricateComponents = 11,

        // 5.5 Small Pump (4)
        SmallPump_PipeGrid3x3 = 12,
        SmallPump_UnclogImpeller = 13,
        SmallPump_CleanFilter = 14,
        SmallPump_ReplaceMechanicalSeal = 15,

        // 5.6 Ballast / Large Pumps A & B (3)
        LargePump_PipeGrid4x4 = 16,
        LargePump_BalancePressures = 17,
        LargePump_RebuildActuator = 18,

        // 5.7 Batteries (3)
        Battery_BalanceCells = 19,
        Battery_ReplaceBusLinks = 20,
        Battery_CalibrateCharger = 21,

        // 5.8 Oxygen Generator (3)
        O2_CalibrateMix = 22,
        O2_CleanFilters = 23,
        O2_SealLeaks = 24,

        // 5.9 Nuclear Reactor (4)
        Reactor_StabilizeCoolant = 25,
        Reactor_CalibrateRods = 26,
        Reactor_SyncTurbine = 27,
        Reactor_BalanceOutput = 28
    }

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
}