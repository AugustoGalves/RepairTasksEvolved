#if CLIENT
using RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator;
using RepairTasksEvolved.Client.Minigames.Implementations.Reactor;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Client.Minigames
{
    public static class Stage7MinigameRegistrar
    {
        public static void RegisterAll()
        {
            ClientMinigameFactory.Register(MinigameId.O2_CalibrateMix, () => new O2CalibrateMixMinigame());
            ClientMinigameFactory.Register(MinigameId.O2_CleanFilters, () => new O2CleanFiltersMinigame());
            ClientMinigameFactory.Register(MinigameId.O2_SealLeaks, () => new O2SealLeaksMinigame());

            ClientMinigameFactory.Register(MinigameId.Reactor_StabilizeCoolant, () => new ReactorStabilizeCoolantMinigame());
            ClientMinigameFactory.Register(MinigameId.Reactor_CalibrateRods, () => new ReactorCalibrateRodsMinigame());
            ClientMinigameFactory.Register(MinigameId.Reactor_SyncTurbine, () => new ReactorSyncTurbineMinigame());
            ClientMinigameFactory.Register(MinigameId.Reactor_BalanceOutput, () => new ReactorBalanceOutputMinigame());
        }
    }
}
#endif