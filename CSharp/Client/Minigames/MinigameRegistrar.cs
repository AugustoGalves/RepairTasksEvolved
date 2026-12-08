#if CLIENT
using RepairTasksEvolved.Client.Minigames.Implementations.Battery;
using RepairTasksEvolved.Client.Minigames.Implementations.Engine;
using RepairTasksEvolved.Client.Minigames.Implementations.LargePump;
using RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal;
using RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator;
using RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor;
using RepairTasksEvolved.Client.Minigames.Implementations.Reactor;
using RepairTasksEvolved.Client.Minigames.Implementations.SmallPump;
using RepairTasksEvolved.Client.Minigames.Implementations.StatusMonitor;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Client.Minigames
{
    public static class MinigameRegistrar
    {
        public static void RegisterAll()
        {
            // Status Monitor (2)
            ClientMinigameFactory.Register(MinigameId.Monitor_CalibrateSensors, () => new MonitorCalibrateSensorsMinigame());
            ClientMinigameFactory.Register(MinigameId.Monitor_ReconnectCables, () => new MonitorReconnectCablesMinigame());

            // Navigation Terminal (3)
            ClientMinigameFactory.Register(MinigameId.Nav_CalibrateGyroscope, () => new NavCalibrateGyroscopeMinigame());
            ClientMinigameFactory.Register(MinigameId.Nav_AlignCoordinates, () => new NavAlignCoordinatesMinigame());
            ClientMinigameFactory.Register(MinigameId.Nav_ReconnectComponents, () => new NavReconnectComponentsMinigame());

            // Power Distributor / Junction Box (2)
            ClientMinigameFactory.Register(MinigameId.Dist_ReconnectWires, () => new DistReconnectWiresMinigame());
            ClientMinigameFactory.Register(MinigameId.Dist_TightenTerminals, () => new DistTightenTerminalsMinigame());

            // Engine (1)
            ClientMinigameFactory.Register(MinigameId.Engine_ShaftSkillCheck, () => new EngineShaftSkillCheckMinigame());

            // Small Pump (1)
            ClientMinigameFactory.Register(MinigameId.SmallPump_PipeGrid5x5, () => new SmallPumpPipeGrid5x5Minigame());

            // Large / Ballast Pump (2)
            ClientMinigameFactory.Register(MinigameId.LargePump_PipeGrid5x5, () => new LargePumpPipeGrid5x5Minigame());
            ClientMinigameFactory.Register(MinigameId.LargePump_CleanFilter, () => new LargePumpCleanFilterMinigame());

            // Battery (1)
            ClientMinigameFactory.Register(MinigameId.Battery_BalanceCells, () => new BatteryBalanceCellsMinigame());

            // Oxygen Generator (2)
            ClientMinigameFactory.Register(MinigameId.O2_CalibrateMix, () => new O2CalibrateMixMinigame());
            ClientMinigameFactory.Register(MinigameId.O2_SealLeaks, () => new O2SealLeaksMinigame());

            // Nuclear Reactor (2)
            ClientMinigameFactory.Register(MinigameId.Reactor_Minesweeper, () => new ReactorMinesweeperMinigame());
            ClientMinigameFactory.Register(MinigameId.Reactor_PipeGrid7x7, () => new ReactorPipeGrid7x7Minigame());
        }
    }
}
#endif