#if CLIENT
using RepairTasksEvolved.Client.Minigames.Implementations.Battery;
using RepairTasksEvolved.Client.Minigames.Implementations.Engine;
using RepairTasksEvolved.Client.Minigames.Implementations.LargePump;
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
            // Status Monitor
            ClientMinigameFactory.Register(MinigameId.Monitor_CalibrateSensors, () => new MonitorCalibrateSensorsMinigame());
            ClientMinigameFactory.Register(MinigameId.Monitor_ReconnectCables, () => new MonitorReconnectCablesMinigame());

            // Power Distributor / Junction Box
            ClientMinigameFactory.Register(MinigameId.Dist_ReconnectWires, () => new DistReconnectWiresMinigame());
            ClientMinigameFactory.Register(MinigameId.Dist_TightenTerminals, () => new DistTightenTerminalsMinigame());

            // Engine
            ClientMinigameFactory.Register(MinigameId.Engine_ShaftSkillCheck, () => new EngineShaftSkillCheckMinigame());

            // Small Pump
            ClientMinigameFactory.Register(MinigameId.SmallPump_PipeGrid3x3, () => new SmallPumpPipeGrid3x3Minigame());

            // Large / Ballast Pump
            ClientMinigameFactory.Register(MinigameId.LargePump_PipeGrid4x4, () => new LargePumpPipeGrid4x4Minigame());
            ClientMinigameFactory.Register(MinigameId.LargePump_CleanFilter, () => new LargePumpCleanFilterMinigame());

            // Battery
            ClientMinigameFactory.Register(MinigameId.Battery_BalanceCells, () => new BatteryBalanceCellsMinigame());

            // Oxygen Generator
            ClientMinigameFactory.Register(MinigameId.O2_CalibrateMix, () => new O2CalibrateMixMinigame());
            ClientMinigameFactory.Register(MinigameId.O2_SealLeaks, () => new O2SealLeaksMinigame());

            // Nuclear Reactor
            ClientMinigameFactory.Register(MinigameId.Reactor_StabilizeCoolant, () => new ReactorStabilizeCoolantMinigame());
            ClientMinigameFactory.Register(MinigameId.Reactor_CalibrateRods, () => new ReactorCalibrateRodsMinigame());
            ClientMinigameFactory.Register(MinigameId.Reactor_BalanceOutput, () => new ReactorBalanceOutputMinigame());
            ClientMinigameFactory.Register(MinigameId.Reactor_SyncTurbine, () => new ReactorSyncTurbineMinigame());
        }
    }
}
#endif