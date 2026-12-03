#if CLIENT
using RepairTasksEvolved.Client.Minigames.Implementations.Battery;
using RepairTasksEvolved.Client.Minigames.Implementations.LargePump;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Client.Minigames
{
    public static class Stage6MinigameRegistrar
    {
        public static void RegisterAll()
        {
            ClientMinigameFactory.Register(MinigameId.LargePump_PipeGrid4x4, () => new LargePumpPipeGrid4x4Minigame());
            ClientMinigameFactory.Register(MinigameId.LargePump_BalancePressures, () => new LargePumpBalancePressuresMinigame());
            ClientMinigameFactory.Register(MinigameId.LargePump_RebuildActuator, () => new LargePumpRebuildActuatorMinigame());

            ClientMinigameFactory.Register(MinigameId.Battery_BalanceCells, () => new BatteryBalanceCellsMinigame());
            ClientMinigameFactory.Register(MinigameId.Battery_ReplaceBusLinks, () => new BatteryReplaceBusLinksMinigame());
            ClientMinigameFactory.Register(MinigameId.Battery_CalibrateCharger, () => new BatteryCalibrateChargerMinigame());
        }
    }
}
#endif