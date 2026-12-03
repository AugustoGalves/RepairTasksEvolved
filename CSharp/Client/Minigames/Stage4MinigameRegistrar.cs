#if CLIENT
using RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal;
using RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor;
using RepairTasksEvolved.Client.Minigames.Implementations.StatusMonitor;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Client.Minigames
{
    public static class Stage4MinigameRegistrar
    {
        public static void RegisterAll()
        {
            ClientMinigameFactory.Register(MinigameId.Monitor_CalibrateSensors, () => new MonitorCalibrateSensorsMinigame());
            ClientMinigameFactory.Register(MinigameId.Monitor_ReconnectCables, () => new MonitorReconnectCablesMinigame());

            ClientMinigameFactory.Register(MinigameId.Nav_CalibrateGyroscope, () => new NavCalibrateGyroscopeMinigame());
            ClientMinigameFactory.Register(MinigameId.Nav_AlignCoordinates, () => new NavAlignCoordinatesMinigame());
            ClientMinigameFactory.Register(MinigameId.Nav_ReconnectComponents, () => new NavReconnectComponentsMinigame());

            ClientMinigameFactory.Register(MinigameId.Dist_ReconnectWires, () => new DistReconnectWiresMinigame());
            ClientMinigameFactory.Register(MinigameId.Dist_TightenTerminals, () => new DistTightenTerminalsMinigame());
            ClientMinigameFactory.Register(MinigameId.Dist_ReplaceFuses, () => new DistReplaceFusesMinigame());
        }
    }
}
#endif