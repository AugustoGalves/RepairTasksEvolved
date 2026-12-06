namespace RepairTasksEvolved.Minigames
{
    public enum EquipmentCategory : byte
    {
        Unsupported = 0,
        StatusMonitor = 1,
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

        // 5.3 Power Distributor / Junction Box (2)
        Dist_ReconnectWires = 6,
        Dist_TightenTerminals = 7,

        // 5.4 Engine (1)
        Engine_ShaftSkillCheck = 9,

        // 5.5 Small Pump (1)
        SmallPump_PipeGrid3x3 = 12,

        // 5.6 Ballast / Large Pumps A & B (2)
        LargePump_PipeGrid4x4 = 16,
        LargePump_CleanFilter = 17,

        // 5.7 Batteries (1)
        Battery_BalanceCells = 19,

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